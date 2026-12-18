using Xibalbalabs.Peek.Events;

namespace Xibalbalabs.Peek.Pipeline;

/// <summary>Entry point for capture code to hand events to Peek without ever blocking.</summary>
public interface IPeekSink
{
    /// <summary>Number of events dropped because the queue was full.</summary>
    long DroppedCount { get; }

    /// <summary>
    /// Queues an event for processing. Never blocks and never throws for a full queue.
    /// </summary>
    /// <returns><see langword="false"/> when the event was dropped.</returns>
    bool TryWrite(PeekEvent peekEvent);
}
