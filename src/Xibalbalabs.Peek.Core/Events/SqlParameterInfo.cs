namespace Xibalbalabs.Peek.Events;

/// <summary>A parameter of a captured SQL command.</summary>
/// <param name="Name">Parameter name as sent to the provider.</param>
/// <param name="Value">Display value, already redacted when the name looks sensitive. <see langword="null"/> for SQL NULL.</param>
/// <param name="DbType">Provider-neutral type name, when known.</param>
public sealed record SqlParameterInfo(string Name, string? Value, string? DbType = null);
