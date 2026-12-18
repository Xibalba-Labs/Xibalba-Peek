using Microsoft.Extensions.Options;

namespace Xibalbalabs.Peek.Sessions;

/// <summary>Thread-safe ring buffer of sessions, bounded by <see cref="PeekOptions.MaxSessions"/>.</summary>
public sealed class SessionStore : ISessionStore
{
    private readonly object _gate = new();
    private readonly Queue<PeekSession> _order = new();
    private readonly Dictionary<Guid, PeekSession> _byId = [];

    /// <summary>Creates a store with an explicit capacity.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is less than 1.</exception>
    public SessionStore(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        Capacity = capacity;
    }

    /// <summary>Creates a store using <see cref="PeekOptions.MaxSessions"/>.</summary>
    public SessionStore(IOptions<PeekOptions> options)
        : this(Validate(options).Value.MaxSessions)
    {
    }

    /// <inheritdoc />
    public int Capacity { get; }

    /// <inheritdoc />
    public int Count
    {
        get { lock (_gate) { return _order.Count; } }
    }

    /// <inheritdoc />
    public void Add(PeekSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_gate)
        {
            if (!_byId.TryAdd(session.Id, session))
            {
                return;
            }

            _order.Enqueue(session);
            while (_order.Count > Capacity)
            {
                var evicted = _order.Dequeue();
                _byId.Remove(evicted.Id);
            }
        }
    }

    /// <inheritdoc />
    public bool TryGet(Guid id, out PeekSession? session)
    {
        lock (_gate)
        {
            return _byId.TryGetValue(id, out session);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<PeekSession> GetAll()
    {
        lock (_gate)
        {
            var snapshot = _order.ToArray();
            Array.Reverse(snapshot);
            return snapshot;
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_gate)
        {
            _order.Clear();
            _byId.Clear();
        }
    }

    private static IOptions<PeekOptions> Validate(IOptions<PeekOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options;
    }
}
