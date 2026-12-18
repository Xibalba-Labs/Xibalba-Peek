using Xibalbalabs.Peek.Analysis;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Core.Tests;

public class PeekSessionTests
{
    private static SqlCommandEvent Sql(PeekSession session, string text = "SELECT 1") =>
        new() { SessionId = session.Id, CommandText = text };

    [Fact]
    public void New_session_is_open_and_empty()
    {
        var session = new PeekSession("GET /orders");

        Assert.Equal("GET /orders", session.Title);
        Assert.False(session.IsCompleted);
        Assert.Null(session.CompletedAt);
        Assert.Empty(session.Events);
        Assert.Empty(session.Findings);
    }

    [Fact]
    public void Add_keeps_arrival_order()
    {
        var session = new PeekSession();
        var first = Sql(session, "SELECT 1");
        var second = Sql(session, "SELECT 2");

        session.Add(first);
        session.Add(second);

        Assert.Equal(new PeekEvent[] { first, second }, session.Events);
    }

    [Fact]
    public void Add_rejects_events_from_another_session()
    {
        var session = new PeekSession();
        var other = new PeekSession();

        Assert.Throws<ArgumentException>(() => session.Add(Sql(other)));
    }

    [Fact]
    public void Events_is_a_snapshot()
    {
        var session = new PeekSession();
        session.Add(Sql(session));
        var snapshot = session.Events;

        session.Add(Sql(session));

        Assert.Single(snapshot);
        Assert.Equal(2, session.Events.Count);
    }

    [Fact]
    public void Complete_is_idempotent()
    {
        var session = new PeekSession();

        session.Complete();
        var firstCompletion = session.CompletedAt;
        session.Complete();

        Assert.True(session.IsCompleted);
        Assert.Equal(firstCompletion, session.CompletedAt);
    }

    [Fact]
    public void AddFinding_attaches_finding()
    {
        var session = new PeekSession();
        var finding = new Finding { Kind = FindingKind.NPlusOne, Message = "47 repeated queries" };

        session.AddFinding(finding);

        Assert.Same(finding, Assert.Single(session.Findings));
    }

    [Fact]
    public async Task Concurrent_adds_are_all_recorded()
    {
        var session = new PeekSession();
        const int Writers = 8;
        const int PerWriter = 500;

        await Task.WhenAll(Enumerable.Range(0, Writers).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < PerWriter; i++)
            {
                session.Add(Sql(session));
            }
        })));

        Assert.Equal(Writers * PerWriter, session.Events.Count);
    }
}
