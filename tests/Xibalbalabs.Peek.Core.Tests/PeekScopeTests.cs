using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Core.Tests;

public class PeekScopeTests
{
    [Fact]
    public void Current_is_null_without_a_scope() => Assert.Null(PeekScope.Current);

    [Fact]
    public void Begin_sets_and_dispose_restores()
    {
        var session = new PeekSession();

        using (PeekScope.Begin(session))
        {
            Assert.Same(session, PeekScope.Current);
        }

        Assert.Null(PeekScope.Current);
    }

    [Fact]
    public void Nested_scopes_restore_the_outer_session()
    {
        var outer = new PeekSession();
        var inner = new PeekSession();

        using (PeekScope.Begin(outer))
        {
            using (PeekScope.Begin(inner))
            {
                Assert.Same(inner, PeekScope.Current);
            }

            Assert.Same(outer, PeekScope.Current);
        }
    }

    [Fact]
    public void Dispose_twice_does_not_clobber_the_outer_scope()
    {
        var outer = new PeekSession();
        var inner = new PeekSession();

        using (PeekScope.Begin(outer))
        {
            var innerScope = PeekScope.Begin(inner);
            innerScope.Dispose();
            innerScope.Dispose();

            Assert.Same(outer, PeekScope.Current);
        }
    }

    [Fact]
    public async Task Scope_flows_across_await_and_task_run()
    {
        var session = new PeekSession();

        using (PeekScope.Begin(session))
        {
            await Task.Delay(1);
            var seenInTask = await Task.Run(() => PeekScope.Current);

            Assert.Same(session, PeekScope.Current);
            Assert.Same(session, seenInTask);
        }
    }

    [Fact]
    public async Task Parallel_flows_do_not_see_each_others_sessions()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            var session = new PeekSession();
            using (PeekScope.Begin(session))
            {
                await Task.Yield();
                await Task.Delay(Random.Shared.Next(1, 5));
                return ReferenceEquals(session, PeekScope.Current);
            }
        }));

        Assert.All(results, Assert.True);
    }
}
