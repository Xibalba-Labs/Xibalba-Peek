namespace Xibalbalabs.Peek.Events;

/// <summary>One parsed frame of an exception stack trace.</summary>
/// <param name="Method">Fully qualified method name.</param>
/// <param name="File">Source file path, when symbols are available.</param>
/// <param name="Line">Source line number, when symbols are available.</param>
/// <param name="IsApplicationCode"><see langword="true"/> for the user's code, <see langword="false"/> for framework and library frames.</param>
public sealed record StackFrameInfo(string Method, string? File, int? Line, bool IsApplicationCode);
