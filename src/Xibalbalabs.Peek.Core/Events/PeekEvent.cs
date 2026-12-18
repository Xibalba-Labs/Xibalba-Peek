namespace Xibalbalabs.Peek.Events;

/// <summary>Base type for everything Peek captures during a session.</summary>
public abstract record PeekEvent
{
    /// <summary>Unique identifier of this event.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Identifier of the session this event belongs to.</summary>
    public Guid SessionId { get; init; }

    /// <summary>UTC time at which the captured operation started.</summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>How long the captured operation took.</summary>
    public TimeSpan Duration { get; init; }
}
