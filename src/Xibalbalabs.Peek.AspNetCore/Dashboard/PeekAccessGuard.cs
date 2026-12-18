using System.Net;
using Microsoft.AspNetCore.Http;

namespace Xibalbalabs.Peek.AspNetCore.Dashboard;

/// <summary>Restricts the dashboard to the local machine unless remote access is explicitly enabled.</summary>
internal static class PeekAccessGuard
{
    public static bool IsAllowed(HttpContext context, PeekOptions options)
    {
        if (options.AllowRemoteAccess)
        {
            return true;
        }

        var remote = context.Connection.RemoteIpAddress;
        if (remote is null || !IPAddress.IsLoopback(remote))
        {
            return false;
        }

        // Rejecting unexpected Host headers defeats DNS-rebinding attacks from web pages.
        var host = context.Request.Host.Host;
        return host is "localhost" or "127.0.0.1" or "::1" or "[::1]"
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>For state-changing requests: an <c>Origin</c> header, when present, must match the request host.</summary>
    public static bool IsSameOrigin(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue("Origin", out var origin) || origin.Count == 0)
        {
            return true;
        }

        return Uri.TryCreate(origin[0], UriKind.Absolute, out var uri)
            && string.Equals(uri.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }
}
