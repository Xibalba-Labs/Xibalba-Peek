namespace Xibalbalabs.Peek;

/// <summary>Configuration for Xibalba Peek.</summary>
public sealed class PeekOptions
{
    /// <summary>Maximum number of sessions kept in memory; the oldest are evicted first. Default 200.</summary>
    public int MaxSessions { get; set; } = 200;

    /// <summary>
    /// Capacity of the queue between capture and processing. When it is full, new events are
    /// dropped and counted instead of blocking the application. Default 10,000.
    /// </summary>
    public int EventQueueCapacity { get; set; } = 10_000;
}
