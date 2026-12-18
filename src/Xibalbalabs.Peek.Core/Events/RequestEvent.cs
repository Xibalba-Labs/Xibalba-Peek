namespace Xibalbalabs.Peek.Events;

/// <summary>An HTTP request handled by the application.</summary>
public sealed record RequestEvent : PeekEvent
{
    /// <summary>HTTP method, for example <c>GET</c>.</summary>
    public required string Method { get; init; }

    /// <summary>Request path without the query string.</summary>
    public required string Path { get; init; }

    /// <summary>Raw query string including the leading <c>?</c>, or empty.</summary>
    public string QueryString { get; init; } = string.Empty;

    /// <summary>Response status code, or <see langword="null"/> while the request is in flight.</summary>
    public int? StatusCode { get; init; }

    /// <summary>Matched route template, when routing resolved one.</summary>
    public string? RouteTemplate { get; init; }

    /// <summary>Request headers after redaction. Multiple values are joined with a comma.</summary>
    public IReadOnlyDictionary<string, string> RequestHeaders { get; init; } = EmptyHeaders;

    /// <summary>Response headers after redaction. Multiple values are joined with a comma.</summary>
    public IReadOnlyDictionary<string, string> ResponseHeaders { get; init; } = EmptyHeaders;

    private static readonly Dictionary<string, string> EmptyHeaders = [];
}
