using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Analysis;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Core.Tests;

public class AnalyzerTests
{
    private static readonly IOptions<PeekOptions> Defaults = Options.Create(new PeekOptions());

    private static SqlCommandEvent Query(PeekSession session, string text, string? value = null, double ms = 1, string? error = null) =>
        new()
        {
            SessionId = session.Id,
            CommandText = text,
            Parameters = value is null ? [] : [new SqlParameterInfo("@id", value, "Int32")],
            Duration = TimeSpan.FromMilliseconds(ms),
            Error = error,
        };

    private static PeekSession SessionWith(Func<PeekSession, IEnumerable<SqlCommandEvent>> events)
    {
        var session = new PeekSession();
        foreach (var e in events(session))
        {
            session.Add(e);
        }

        return session;
    }

    private const string PostsByBlog = "SELECT * FROM Posts WHERE BlogId = @id";

    [Fact]
    public void NPlusOne_is_reported_for_repeated_shapes_with_different_parameters()
    {
        var session = SessionWith(s => Enumerable.Range(1, 6).Select(i => Query(s, PostsByBlog, i.ToString())));

        var finding = Assert.Single(new NPlusOneAnalyzer(Defaults).Analyze(session));

        Assert.Equal(FindingKind.NPlusOne, finding.Kind);
        Assert.Equal(6, finding.RelatedEventIds.Count);
        Assert.Contains("6 times", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NPlusOne_is_critical_far_above_the_threshold()
    {
        var session = SessionWith(s => Enumerable.Range(1, 25).Select(i => Query(s, PostsByBlog, i.ToString())));

        var finding = Assert.Single(new NPlusOneAnalyzer(Defaults).Analyze(session));

        Assert.Equal(FindingSeverity.Critical, finding.Severity);
    }

    [Fact]
    public void NPlusOne_ignores_counts_below_the_threshold_and_failed_commands()
    {
        var few = SessionWith(s => Enumerable.Range(1, 4).Select(i => Query(s, PostsByBlog, i.ToString())));
        var failed = SessionWith(s => Enumerable.Range(1, 8).Select(i => Query(s, PostsByBlog, i.ToString(), error: "x")));

        Assert.Empty(new NPlusOneAnalyzer(Defaults).Analyze(few));
        Assert.Empty(new NPlusOneAnalyzer(Defaults).Analyze(failed));
    }

    [Fact]
    public void NPlusOne_threshold_is_configurable()
    {
        var session = SessionWith(s => Enumerable.Range(1, 3).Select(i => Query(s, PostsByBlog, i.ToString())));
        var analyzer = new NPlusOneAnalyzer(Options.Create(new PeekOptions { NPlusOneThreshold = 3 }));

        Assert.Single(analyzer.Analyze(session));
    }

    [Fact]
    public void Identical_queries_are_duplicates_not_n_plus_one()
    {
        var session = SessionWith(s => Enumerable.Range(1, 6).Select(_ => Query(s, PostsByBlog, "1")));

        Assert.Empty(new NPlusOneAnalyzer(Defaults).Analyze(session));
        var duplicate = Assert.Single(new DuplicateQueryAnalyzer(Defaults).Analyze(session));
        Assert.Equal(FindingKind.DuplicateQuery, duplicate.Kind);
        Assert.Equal(6, duplicate.RelatedEventIds.Count);
    }

    [Fact]
    public void Duplicate_pair_is_reported_but_distinct_queries_are_not()
    {
        var pair = SessionWith(s => [Query(s, PostsByBlog, "1"), Query(s, PostsByBlog, "1"), Query(s, PostsByBlog, "2")]);
        var distinct = SessionWith(s => [Query(s, PostsByBlog, "1"), Query(s, PostsByBlog, "2")]);

        Assert.Single(new DuplicateQueryAnalyzer(Defaults).Analyze(pair));
        Assert.Empty(new DuplicateQueryAnalyzer(Defaults).Analyze(distinct));
    }

    [Fact]
    public void Duplicates_inside_an_n_plus_one_group_are_not_reported_twice()
    {
        var session = SessionWith(s => new[] { "1", "2", "3", "4", "5", "5" }.Select(v => Query(s, PostsByBlog, v)));

        Assert.Single(new NPlusOneAnalyzer(Defaults).Analyze(session));
        Assert.Empty(new DuplicateQueryAnalyzer(Defaults).Analyze(session));
    }

    [Fact]
    public void Slow_queries_are_reported_once_per_shape()
    {
        var session = SessionWith(s => [Query(s, "SELECT 1", ms: 450), Query(s, "SELECT 1", ms: 600), Query(s, "SELECT 2", ms: 5)]);

        var finding = Assert.Single(new SlowQueryAnalyzer(Defaults).Analyze(session));

        Assert.Equal(FindingKind.SlowQuery, finding.Kind);
        Assert.Equal(2, finding.RelatedEventIds.Count);
        Assert.Contains("600 ms", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Very_slow_queries_are_critical()
    {
        var session = SessionWith(s => [Query(s, "SELECT 1", ms: 1500)]);

        Assert.Equal(FindingSeverity.Critical, Assert.Single(new SlowQueryAnalyzer(Defaults).Analyze(session)).Severity);
    }

    [Fact]
    public void Too_many_queries_is_reported_above_the_limit()
    {
        var options = Options.Create(new PeekOptions { MaxQueriesPerRequest = 3 });
        var over = SessionWith(s => Enumerable.Range(1, 4).Select(i => Query(s, $"SELECT {i} FROM t{i}")));
        var at = SessionWith(s => Enumerable.Range(1, 3).Select(i => Query(s, $"SELECT {i} FROM t{i}")));

        Assert.Equal(FindingKind.TooManyQueries, Assert.Single(new TooManyQueriesAnalyzer(options).Analyze(over)).Kind);
        Assert.Empty(new TooManyQueriesAnalyzer(options).Analyze(at));
    }

    [Fact]
    public void SessionAnalyzer_attaches_findings_from_all_analyzers_and_survives_a_failing_one()
    {
        var session = SessionWith(s => Enumerable.Range(1, 6).Select(i => Query(s, PostsByBlog, i.ToString(), ms: 300)));
        var analyzer = new SessionAnalyzer([new ThrowingAnalyzer(), new NPlusOneAnalyzer(Defaults), new SlowQueryAnalyzer(Defaults)]);

        analyzer.Analyze(session);

        Assert.Equal(
            new[] { FindingKind.NPlusOne, FindingKind.SlowQuery },
            session.Findings.Select(f => f.Kind).OrderBy(k => k));
    }

    private sealed class ThrowingAnalyzer : IFindingAnalyzer
    {
        public IEnumerable<Finding> Analyze(PeekSession session) => throw new InvalidOperationException("analyzer bug");
    }
}

public class ExceptionEventFactoryTests
{
    private static Exception Catch(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            return ex;
        }

        throw new InvalidOperationException("Nothing was thrown.");
    }

    private static void ThrowHere() => throw new InvalidOperationException("boom");

    private static Exception ParseFailureA() => Catch(() => int.Parse("x", System.Globalization.CultureInfo.InvariantCulture));

    private static Exception ParseFailureB() => Catch(() => int.Parse("y", System.Globalization.CultureInfo.InvariantCulture));

    private static async Task ThrowAfterAwait()
    {
        await Task.Yield();
        throw new InvalidOperationException("async boom");
    }

    [Fact]
    public void Captures_type_message_and_application_frames_first()
    {
        var id = Guid.NewGuid();

        var captured = ExceptionEventFactory.Create(Catch(ThrowHere), id);

        Assert.Equal(id, captured.SessionId);
        Assert.Equal("System.InvalidOperationException", captured.ExceptionType);
        Assert.Equal("boom", captured.Message);
        var top = captured.StackFrames[0];
        Assert.EndsWith(".ThrowHere", top.Method, StringComparison.Ordinal);
        Assert.True(top.IsApplicationCode);
    }

    [Fact]
    public void Framework_frames_are_marked_as_such()
    {
        var captured = ExceptionEventFactory.Create(ParseFailureA(), Guid.NewGuid());

        Assert.False(captured.StackFrames[0].IsApplicationCode);
        Assert.Contains(captured.StackFrames, f => f.IsApplicationCode);
    }

    [Fact]
    public void Fingerprint_is_stable_per_site_and_differs_between_sites()
    {
        var a1 = ExceptionEventFactory.Create(ParseFailureA(), Guid.NewGuid());
        var a2 = ExceptionEventFactory.Create(ParseFailureA(), Guid.NewGuid());
        var b = ExceptionEventFactory.Create(ParseFailureB(), Guid.NewGuid());

        Assert.Equal(a1.Fingerprint, a2.Fingerprint);
        Assert.NotEqual(a1.Fingerprint, b.Fingerprint);
        Assert.Equal(16, a1.Fingerprint.Length);
    }

    [Fact]
    public async Task Async_state_machine_frames_show_the_original_method_name()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(ThrowAfterAwait);

        var captured = ExceptionEventFactory.Create(ex, Guid.NewGuid());

        Assert.EndsWith(".ThrowAfterAwait", captured.StackFrames[0].Method, StringComparison.Ordinal);
        Assert.DoesNotContain("MoveNext", captured.StackFrames[0].Method, StringComparison.Ordinal);
    }

    [Fact]
    public void Inner_exceptions_are_captured()
    {
        var outer = new InvalidOperationException("outer", new ArgumentException("inner"));

        var captured = ExceptionEventFactory.Create(outer, Guid.NewGuid());

        Assert.Equal("System.ArgumentException", captured.InnerException?.ExceptionType);
        Assert.Equal("inner", captured.InnerException?.Message);
    }

    [Fact]
    public void An_exception_that_was_never_thrown_has_no_frames()
    {
        var captured = ExceptionEventFactory.Create(new InvalidOperationException("x"), Guid.NewGuid());

        Assert.Empty(captured.StackFrames);
        Assert.NotEmpty(captured.Fingerprint);
    }
}
