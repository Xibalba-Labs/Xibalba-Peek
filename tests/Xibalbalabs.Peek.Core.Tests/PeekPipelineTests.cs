using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Pipeline;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Core.Tests;

public class PeekPipelineTests
{
    private static SqlCommandEvent Sql(Guid sessionId) =>
        new() { SessionId = sessionId, CommandText = "SELECT 1" };

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition was not met in time.");
            }

            await Task.Delay(10);
        }
    }

    [Fact]
    public void TryWrite_succeeds_while_there_is_room()
    {
        var channel = new PeekEventChannel(2);

        Assert.True(channel.TryWrite(Sql(Guid.NewGuid())));
        Assert.Equal(0, channel.DroppedCount);
    }

    [Fact]
    public void TryWrite_drops_and_counts_when_full_without_blocking()
    {
        var channel = new PeekEventChannel(2);
        var id = Guid.NewGuid();

        Assert.True(channel.TryWrite(Sql(id)));
        Assert.True(channel.TryWrite(Sql(id)));
        Assert.False(channel.TryWrite(Sql(id)));
        Assert.False(channel.TryWrite(Sql(id)));

        Assert.Equal(2, channel.DroppedCount);
    }

    [Fact]
    public async Task Processor_delivers_events_to_their_session()
    {
        var store = new SessionStore(10);
        var channel = new PeekEventChannel(100);
        var session = new PeekSession();
        store.Add(session);
        using var processor = new PeekEventProcessor(channel, store);

        await processor.StartAsync(CancellationToken.None);
        channel.TryWrite(Sql(session.Id));
        channel.TryWrite(Sql(session.Id));
        await WaitUntil(() => session.Events.Count == 2);
        await processor.StopAsync(CancellationToken.None);

        Assert.Equal(2, session.Events.Count);
    }

    [Fact]
    public async Task Processor_ignores_events_of_unknown_sessions_and_keeps_running()
    {
        var store = new SessionStore(10);
        var channel = new PeekEventChannel(100);
        var session = new PeekSession();
        store.Add(session);
        using var processor = new PeekEventProcessor(channel, store);

        await processor.StartAsync(CancellationToken.None);
        channel.TryWrite(Sql(Guid.NewGuid()));
        channel.TryWrite(Sql(session.Id));
        await WaitUntil(() => session.Events.Count == 1);
        await processor.StopAsync(CancellationToken.None);

        Assert.Single(session.Events);
    }

    [Fact]
    public async Task Concurrent_writers_lose_no_events_when_queue_is_large_enough()
    {
        var store = new SessionStore(10);
        var channel = new PeekEventChannel(10_000);
        var session = new PeekSession();
        store.Add(session);
        using var processor = new PeekEventProcessor(channel, store);
        await processor.StartAsync(CancellationToken.None);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(writer => Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                channel.TryWrite(Sql(session.Id));
            }
        })));
        await WaitUntil(() => session.Events.Count == 4000);
        await processor.StopAsync(CancellationToken.None);

        Assert.Equal(0, channel.DroppedCount);
        Assert.Equal(4000, session.Events.Count);
    }
}
