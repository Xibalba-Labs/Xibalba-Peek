namespace Xibalbalabs.Peek.Pipeline;

/// <summary>What happened in a <see cref="PeekUpdate"/>.</summary>
public enum PeekUpdateKind
{
    /// <summary>A new session was opened.</summary>
    SessionStarted,

    /// <summary>An event was added to a session.</summary>
    EventAdded,

    /// <summary>A session was completed.</summary>
    SessionCompleted,

    /// <summary>The store was cleared.</summary>
    Cleared,
}

/// <summary>A lightweight notification that something changed, for live dashboards.</summary>
/// <param name="Kind">What changed.</param>
/// <param name="SessionId">The affected session, when applicable.</param>
/// <param name="EventId">The added event, when applicable.</param>
public sealed record PeekUpdate(PeekUpdateKind Kind, Guid? SessionId = null, Guid? EventId = null);
