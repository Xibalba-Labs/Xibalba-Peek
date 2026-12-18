using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Dashboard;
using Xibalbalabs.Peek.Pipeline;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.AspNetCore.Dashboard;

/// <summary>Serves the dashboard UI, its JSON API and the live SSE stream. Mounted under the route prefix.</summary>
internal sealed class PeekDashboardMiddleware(
    RequestDelegate next,
    ISessionStore store,
    IPeekBroadcaster broadcaster,
    IOptions<PeekOptions> options)
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(15);
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; "
        + "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public async Task InvokeAsync(HttpContext context)
    {
        if (!PeekAccessGuard.IsAllowed(context, options.Value))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        context.Response.Headers.XContentTypeOptions = "nosniff";

        var path = context.Request.Path.Value ?? string.Empty;
        var method = context.Request.Method;

        if (path.Length == 0)
        {
            context.Response.Redirect($"{context.Request.PathBase}/{context.Request.QueryString}");
            return;
        }

        if (path.StartsWith("/api/", StringComparison.Ordinal))
        {
            await HandleApiAsync(context, path, method).ConfigureAwait(false);
            return;
        }

        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method))
        {
            await ServeAssetAsync(context, path).ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    }

    private async Task HandleApiAsync(HttpContext context, string path, string method)
    {
        switch (path)
        {
            case "/api/sessions" when HttpMethods.IsGet(method):
                await WriteJsonAsync(context, store.GetAll().Select(SessionMapper.ToSummary)).ConfigureAwait(false);
                return;

            case "/api/exceptions" when HttpMethods.IsGet(method):
                await WriteJsonAsync(context, ExceptionMapper.Group(store.GetAll())).ConfigureAwait(false);
                return;

            case "/api/stream" when HttpMethods.IsGet(method):
                await StreamAsync(context).ConfigureAwait(false);
                return;

            case "/api/clear" when HttpMethods.IsPost(method):
                if (!PeekAccessGuard.IsSameOrigin(context))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }

                store.Clear();
                broadcaster.Publish(new PeekUpdate(PeekUpdateKind.Cleared));
                context.Response.StatusCode = StatusCodes.Status204NoContent;
                return;
        }

        const string SessionPrefix = "/api/sessions/";
        if (path.StartsWith(SessionPrefix, StringComparison.Ordinal) && HttpMethods.IsGet(method))
        {
            if (Guid.TryParse(path.AsSpan(SessionPrefix.Length), out var id) && store.TryGet(id, out var session) && session is not null)
            {
                await WriteJsonAsync(context, SessionMapper.ToDetail(session)).ConfigureAwait(false);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status404NotFound;
    }

    private static async Task ServeAssetAsync(HttpContext context, string path)
    {
        var relative = path == "/" ? "index.html" : path;
        await using var asset = DashboardAssets.Open(relative) is { } stream ? stream : null;
        if (asset is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!ContentTypes.TryGetContentType(relative, out var contentType))
        {
            contentType = "application/octet-stream";
        }

        context.Response.ContentType = contentType;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
        if (!HttpMethods.IsHead(context.Request.Method))
        {
            await asset.CopyToAsync(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
        }
    }

    private static async Task WriteJsonAsync<T>(HttpContext context, T value)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        await JsonSerializer.SerializeAsync(context.Response.Body, value, SessionMapper.Json, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// Server-Sent Events. A <c>snapshot</c> event with all sessions is sent on connect, which also
    /// covers reconnects (a browser resumes with <c>Last-Event-ID</c>, but a fresh snapshot is
    /// simpler and always correct). <c>update</c> events follow for every change.
    /// </summary>
    private async Task StreamAsync(HttpContext context)
    {
        var ct = context.RequestAborted;
        var response = context.Response;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-store";
        response.Headers["X-Accel-Buffering"] = "no";

        // Subscribe before the snapshot so nothing that happens in between is lost.
        using var subscription = broadcaster.Subscribe();
        long eventId = 0;

        async Task SendAsync(string name, object payload)
        {
            var json = JsonSerializer.Serialize(payload, SessionMapper.Json);
            await response.WriteAsync($"id: {++eventId}\nevent: {name}\ndata: {json}\n\n", ct).ConfigureAwait(false);
            await response.Body.FlushAsync(ct).ConfigureAwait(false);
        }

        try
        {
            await SendAsync("snapshot", store.GetAll().Select(SessionMapper.ToSummary).ToList()).ConfigureAwait(false);

            while (!ct.IsCancellationRequested)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                wait.CancelAfter(HeartbeatInterval);
                try
                {
                    if (!await subscription.Reader.WaitToReadAsync(wait.Token).ConfigureAwait(false))
                    {
                        break;
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    await response.WriteAsync(": keep-alive\n\n", ct).ConfigureAwait(false);
                    await response.Body.FlushAsync(ct).ConfigureAwait(false);
                    continue;
                }

                while (subscription.Reader.TryRead(out var update))
                {
                    SessionSummary? summary = update.SessionId is { } id && store.TryGet(id, out var session) && session is not null
                        ? SessionMapper.ToSummary(session)
                        : null;
                    await SendAsync("update", new { update.Kind, update.SessionId, update.EventId, Session = summary }).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Client disconnected.
        }
    }
}
