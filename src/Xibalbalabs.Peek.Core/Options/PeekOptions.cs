namespace Xibalbalabs.Peek;

/// <summary>Configuration for Xibalba Peek.</summary>
public sealed class PeekOptions
{
    /// <summary>Maximum number of sessions kept in memory; the oldest are evicted first. Default 200.</summary>
    public int MaxSessions { get; set; } = 200;

    /// <summary>
    /// Capacity of the queue between capture and processing. When it is full, new events are
    /// dropped and counted instead of blocking the application. Default 10,000.
    /// </summary>
    public int EventQueueCapacity { get; set; } = 10_000;

    /// <summary>URL prefix under which the dashboard is served. Must start with <c>/</c>. Default <c>/_peek</c>.</summary>
    public string RoutePrefix { get; set; } = "/_peek";

    /// <summary>Queries slower than this are reported as slow. Default 200 ms.</summary>
    public TimeSpan SlowQueryThreshold { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Number of executions of the same query shape within one session from which it is
    /// reported as N+1. Default 5.
    /// </summary>
    public int NPlusOneThreshold { get; set; } = 5;

    /// <summary>Sessions with more SQL commands than this are flagged. Default 100.</summary>
    public int MaxQueriesPerRequest { get; set; } = 100;

    /// <summary>Whether request and response bodies are captured. Off by default.</summary>
    public bool CaptureBodies { get; set; }

    /// <summary>Maximum number of body bytes captured per request or response. Default 16 KiB.</summary>
    public int MaxBodyBytes { get; set; } = 16 * 1024;

    /// <summary>
    /// Allows Peek to run outside the Development environment. Leave off unless you fully
    /// understand the exposure: captured data can include sensitive information.
    /// </summary>
    public bool AllowOutsideDevelopment { get; set; }

    /// <summary>
    /// Allows the dashboard to be reached from non-loopback addresses and any Host header, for
    /// example from a container or a dev tunnel. Off by default.
    /// </summary>
    public bool AllowRemoteAccess { get; set; }

    /// <summary>Header names whose values are replaced by a mask (case-insensitive).</summary>
    public HashSet<string> RedactedHeaders { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization",
        "Proxy-Authorization",
        "Cookie",
        "Set-Cookie",
        "X-Api-Key",
    };

    /// <summary>
    /// Name fragments (case-insensitive) that mark a JSON property or SQL parameter as sensitive.
    /// The match is deliberately conservative: a name that contains a fragment is masked.
    /// </summary>
    public HashSet<string> SensitiveNames { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "password",
        "passwd",
        "pwd",
        "secret",
        "token",
        "key",
        "authorization",
        "credential",
        "connectionstring",
    };
}
