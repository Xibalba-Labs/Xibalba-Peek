namespace Xibalbalabs.Peek.Sessions;

/// <summary>In-memory store of the most recent sessions.</summary>
public interface ISessionStore
{
    /// <summary>Maximum number of sessions retained.</summary>
    int Capacity { get; }

    /// <summary>Number of sessions currently retained.</summary>
    int Count { get; }

    /// <summary>
    /// Adds a session, evicting the oldest one when the store is full.
    /// Adding a session that is already stored has no effect.
    /// </summary>
    void Add(PeekSession session);

    /// <summary>Looks up a session by identifier.</summary>
    bool TryGet(Guid id, out PeekSession? session);

    /// <summary>A snapshot of the retained sessions, newest first.</summary>
    IReadOnlyList<PeekSession> GetAll();

    /// <summary>Removes every session.</summary>
    void Clear();
}
