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
        using var processor = new PeekEventProcessor(channel, store, new PeekBroadcaster());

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
        using var processor = new PeekEventProcessor(channel, store, new PeekBroadcaster());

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
        using var processor = new PeekEventProcessor(channel, store, new PeekBroadcaster());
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

public class PeekBroadcasterTests
{
    [Fact]
    public async Task Subscribers_each_receive_published_updates()
    {
        var broadcaster = new PeekBroadcaster();
        using var a = broadcaster.Subscribe();
        using var b = broadcaster.Subscribe();
        var update = new PeekUpdate(PeekUpdateKind.SessionStarted, Guid.NewGuid());

        broadcaster.Publish(update);

        Assert.Same(update, await a.Reader.ReadAsync());
        Assert.Same(update, await b.Reader.ReadAsync());
    }

    [Fact]
    public void Dispose_unsubscribes_and_completes_the_reader()
    {
        var broadcaster = new PeekBroadcaster();
        var subscription = broadcaster.Subscribe();
        Assert.Equal(1, broadcaster.SubscriberCount);

        subscription.Dispose();
        subscription.Dispose();

        Assert.Equal(0, broadcaster.SubscriberCount);
        Assert.True(subscription.Reader.Completion.IsCompleted);
    }

    [Fact]
    public void Publish_without_subscribers_is_a_no_op()
    {
        new PeekBroadcaster().Publish(new PeekUpdate(PeekUpdateKind.Cleared));
    }

    [Fact]
    public async Task Slow_subscriber_loses_oldest_updates_and_never_blocks_the_publisher()
    {
        var broadcaster = new PeekBroadcaster();
        using var slow = broadcaster.Subscribe();

        for (var i = 0; i < 1000; i++)
        {
            broadcaster.Publish(new PeekUpdate(PeekUpdateKind.EventAdded, EventId: Guid.NewGuid()));
        }

        var last = new PeekUpdate(PeekUpdateKind.Cleared);
        broadcaster.Publish(last);

        PeekUpdate? latest = null;
        while (slow.Reader.TryRead(out var item))
        {
            latest = item;
        }

        Assert.Same(last, latest);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Processor_publishes_EventAdded_updates()
    {
        var store = new SessionStore(10);
        var channel = new PeekEventChannel(100);
        var broadcaster = new PeekBroadcaster();
        var session = new PeekSession();
        store.Add(session);
        using var subscription = broadcaster.Subscribe();
        using var processor = new PeekEventProcessor(channel, store, broadcaster);
        await processor.StartAsync(CancellationToken.None);

        var sqlEvent = new SqlCommandEvent { SessionId = session.Id, CommandText = "SELECT 1" };
        channel.TryWrite(sqlEvent);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var update = await subscription.Reader.ReadAsync(timeout.Token);
        await processor.StopAsync(CancellationToken.None);

        Assert.Equal(PeekUpdateKind.EventAdded, update.Kind);
        Assert.Equal(session.Id, update.SessionId);
        Assert.Equal(sqlEvent.Id, update.EventId);
    }
}

public class PeekSessionCompletionTests
{
    [Fact]
    public async Task Request_event_completes_the_session_and_notifies()
    {
        var store = new SessionStore(10);
        var channel = new PeekEventChannel(100);
        var broadcaster = new PeekBroadcaster();
        var session = new PeekSession();
        store.Add(session);
        using var subscription = broadcaster.Subscribe();
        using var processor = new PeekEventProcessor(channel, store, broadcaster);
        await processor.StartAsync(CancellationToken.None);

        channel.TryWrite(new RequestEvent { SessionId = session.Id, Method = "GET", Path = "/" });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var kinds = new List<PeekUpdateKind>
        {
            (await subscription.Reader.ReadAsync(timeout.Token)).Kind,
            (await subscription.Reader.ReadAsync(timeout.Token)).Kind,
        };
        await processor.StopAsync(CancellationToken.None);

        Assert.Equal(new[] { PeekUpdateKind.EventAdded, PeekUpdateKind.SessionCompleted }, kinds);
        Assert.True(session.IsCompleted);
    }
}

public class PeekAnalysisPipelineTests
{
    [Fact]
    public async Task Completed_request_sessions_are_analyzed_before_listeners_are_told()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new PeekOptions());
        var store = new SessionStore(10);
        var channel = new PeekEventChannel(100);
        var broadcaster = new PeekBroadcaster();
        var session = new PeekSession();
        store.Add(session);
        using var subscription = broadcaster.Subscribe();
        using var processor = new PeekEventProcessor(
            channel, store, broadcaster, new Xibalbalabs.Peek.Analysis.SessionAnalyzer([new Xibalbalabs.Peek.Analysis.NPlusOneAnalyzer(options)]));
        await processor.StartAsync(CancellationToken.None);

        for (var i = 1; i <= 6; i++)
        {
            channel.TryWrite(new SqlCommandEvent
            {
                SessionId = session.Id,
                CommandText = "SELECT * FROM t WHERE id = @id",
                Parameters = [new SqlParameterInfo("@id", i.ToString(System.Globalization.CultureInfo.InvariantCulture))],
            });
        }

        channel.TryWrite(new RequestEvent { SessionId = session.Id, Method = "GET", Path = "/" });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        PeekUpdate update;
        do
        {
            update = await subscription.Reader.ReadAsync(timeout.Token);
        }
        while (update.Kind != PeekUpdateKind.SessionCompleted);
        await processor.StopAsync(CancellationToken.None);

        Assert.Single(session.Findings);
        Assert.Equal(Xibalbalabs.Peek.Analysis.FindingKind.NPlusOne, session.Findings[0].Kind);
    }
}
