using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Pipeline;
using Xibalbalabs.Peek.Redaction;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.AspNetCore.Capture;

/// <summary>Opens a session per request, makes it ambient, and records the request when it finishes.</summary>
internal sealed class PeekCaptureMiddleware(
    RequestDelegate next,
    IPeekSink sink,
    ISessionStore store,
    IPeekBroadcaster broadcaster,
    Redactor redactor)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var session = new PeekSession($"{request.Method} {request.Path}");
        store.Add(session);
        broadcaster.Publish(new PeekUpdate(PeekUpdateKind.SessionStarted, session.Id));

        var startedAt = DateTimeOffset.UtcNow;
        var started = Stopwatch.GetTimestamp();
        var faulted = false;
        Exception? thrown = null;

        using (PeekScope.Begin(session))
        {
            try
            {
                await next(context).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                faulted = true;
                thrown = exception;
                throw;
            }
            finally
            {
                // An exception handler further down the pipeline may have swallowed the error.
                var error = thrown ?? context.Features.Get<IExceptionHandlerFeature>()?.Error;
                if (error is not null)
                {
                    sink.TryWrite(ExceptionEventFactory.Create(error, session.Id));
                }

                sink.TryWrite(BuildRequestEvent(context, session.Id, startedAt, Stopwatch.GetElapsedTime(started), faulted));
            }
        }
    }

    private RequestEvent BuildRequestEvent(HttpContext context, Guid sessionId, DateTimeOffset startedAt, TimeSpan duration, bool faulted)
    {
        var request = context.Request;
        var response = context.Response;

        return new RequestEvent
        {
            SessionId = sessionId,
            Timestamp = startedAt,
            Duration = duration,
            Method = request.Method,
            Path = request.Path.Value ?? string.Empty,
            QueryString = request.QueryString.Value ?? string.Empty,
            StatusCode = faulted && !response.HasStarted ? StatusCodes.Status500InternalServerError : response.StatusCode,
            RouteTemplate = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText,
            RequestHeaders = redactor.RedactHeaders(request.Headers.Select(h => KeyValuePair.Create(h.Key, h.Value.ToString()))),
            ResponseHeaders = redactor.RedactHeaders(response.Headers.Select(h => KeyValuePair.Create(h.Key, h.Value.ToString()))),
        };
    }
}
