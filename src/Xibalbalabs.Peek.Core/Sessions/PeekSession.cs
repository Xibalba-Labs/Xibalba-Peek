using Xibalbalabs.Peek.Analysis;
using Xibalbalabs.Peek.Events;

namespace Xibalbalabs.Peek.Sessions;

/// <summary>
/// One captured unit of work, normally a single HTTP request, with the events and findings
/// recorded while it ran. All members are safe to use from multiple threads.
/// </summary>
public sealed class PeekSession
{
    private readonly object _gate = new();
    private readonly List<PeekEvent> _events = [];
    private readonly List<Finding> _findings = [];
    private string _title;
    private DateTimeOffset? _completedAt;

    /// <summary>Creates a new open session.</summary>
    /// <param name="title">Short display title, for example <c>GET /orders</c>.</param>
    public PeekSession(string title = "")
    {
        ArgumentNullException.ThrowIfNull(title);
        _title = title;
        StartedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Unique identifier of the session.</summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>UTC time the session started.</summary>
    public DateTimeOffset StartedAt { get; }

    /// <summary>Short display title.</summary>
    public string Title
    {
        get { lock (_gate) { return _title; } }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (_gate) { _title = value; }
        }
    }

    /// <summary>UTC time the session completed, or <see langword="null"/> while it is open.</summary>
    public DateTimeOffset? CompletedAt
    {
        get { lock (_gate) { return _completedAt; } }
    }

    /// <summary><see langword="true"/> once <see cref="Complete"/> has been called.</summary>
    public bool IsCompleted => CompletedAt is not null;

    /// <summary>A snapshot of the events recorded so far, in arrival order.</summary>
    public IReadOnlyList<PeekEvent> Events
    {
        get { lock (_gate) { return _events.ToArray(); } }
    }

    /// <summary>A snapshot of the findings attached so far.</summary>
    public IReadOnlyList<Finding> Findings
    {
        get { lock (_gate) { return _findings.ToArray(); } }
    }

    /// <summary>Records an event. The event must belong to this session.</summary>
    /// <exception cref="ArgumentException">The event's <see cref="PeekEvent.SessionId"/> differs from <see cref="Id"/>.</exception>
    public void Add(PeekEvent peekEvent)
    {
        ArgumentNullException.ThrowIfNull(peekEvent);
        if (peekEvent.SessionId != Id)
        {
            throw new ArgumentException("The event belongs to a different session.", nameof(peekEvent));
        }

        lock (_gate) { _events.Add(peekEvent); }
    }

    /// <summary>Attaches an analyzer finding to the session.</summary>
    public void AddFinding(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        lock (_gate) { _findings.Add(finding); }
    }

    /// <summary>Marks the session as completed. Calling it again has no effect.</summary>
    public void Complete()
    {
        lock (_gate) { _completedAt ??= DateTimeOffset.UtcNow; }
    }
}
