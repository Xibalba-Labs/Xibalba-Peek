namespace Xibalbalabs.Peek.Sessions;

/// <summary>
/// Ambient access to the session currently being captured. The value flows with the
/// logical execution context, so work started inside a request (including after
/// <c>await</c> and in <c>Task.Run</c>) sees the same session.
/// </summary>
public static class PeekScope
{
    private static readonly AsyncLocal<PeekSession?> CurrentSession = new();

    /// <summary>The session for the current logical flow, or <see langword="null"/> when none is active.</summary>
    public static PeekSession? Current => CurrentSession.Value;

    /// <summary>
    /// Makes <paramref name="session"/> the current session until the returned object is disposed,
    /// which restores the previous one.
    /// </summary>
    public static IDisposable Begin(PeekSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var previous = CurrentSession.Value;
        CurrentSession.Value = session;
        return new Restorer(previous);
    }

    private sealed class Restorer(PeekSession? previous) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                CurrentSession.Value = previous;
            }
        }
    }
}
