using Microsoft.Extensions.Hosting;
using Xibalbalabs.Peek.Analysis;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Pipeline;

/// <summary>
/// Background consumer that moves queued events into their sessions, completes and analyzes
/// request sessions, and notifies subscribers.
/// Events whose session is no longer in the store (for example, already evicted) are ignored.
/// </summary>
public sealed class PeekEventProcessor(
    PeekEventChannel channel,
    ISessionStore store,
    IPeekBroadcaster broadcaster,
    SessionAnalyzer? analyzer = null) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var peekEvent in channel.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                if (store.TryGet(peekEvent.SessionId, out var session) && session is not null)
                {
                    session.Add(peekEvent);

                    // The request event is always the last one written for a request session.
                    var completes = peekEvent is RequestEvent;
                    if (completes)
                    {
                        // Findings first: a session reported as completed must already carry them.
                        analyzer?.Analyze(session);
                        session.Complete();
                    }

                    broadcaster.Publish(new PeekUpdate(PeekUpdateKind.EventAdded, peekEvent.SessionId, peekEvent.Id));
                    if (completes)
                    {
                        broadcaster.Publish(new PeekUpdate(PeekUpdateKind.SessionCompleted, peekEvent.SessionId));
                    }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }
}
