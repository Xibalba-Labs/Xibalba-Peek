namespace Xibalbalabs.Peek.Events;

/// <summary>An exception observed while handling a session.</summary>
public sealed record ExceptionEvent : PeekEvent
{
    /// <summary>Full name of the exception type.</summary>
    public required string ExceptionType { get; init; }

    /// <summary>The exception message.</summary>
    public required string Message { get; init; }

    /// <summary>Parsed stack frames, innermost first.</summary>
    public IReadOnlyList<StackFrameInfo> StackFrames { get; init; } = [];

    /// <summary>Stable hash used to group repeated occurrences of the same failure.</summary>
    public string Fingerprint { get; init; } = string.Empty;

    /// <summary>The inner exception, if any.</summary>
    public ExceptionEvent? InnerException { get; init; }
}
