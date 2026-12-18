using System.Text.Json;
using System.Text.Json.Serialization;
using Xibalbalabs.Peek.Analysis;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.AspNetCore.Dashboard;

internal sealed record SessionSummary(
    Guid Id,
    string Title,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    bool IsCompleted,
    string? Method,
    string? Path,
    int? StatusCode,
    double? DurationMs,
    int QueryCount,
    int ExceptionCount,
    int FindingCount);

internal sealed record SessionDetail(
    SessionSummary Summary,
    IReadOnlyList<PeekEvent> Events,
    IReadOnlyList<Finding> Findings);

internal sealed record ExceptionOccurrence(Guid SessionId, Guid EventId, DateTimeOffset Timestamp, string SessionTitle);

internal sealed record ExceptionGroup(
    string Fingerprint,
    string ExceptionType,
    string Message,
    int Count,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen,
    StackFrameInfo? TopFrame,
    IReadOnlyList<StackFrameInfo> StackFrames,
    IReadOnlyList<ExceptionOccurrence> Occurrences);

internal static class ExceptionMapper
{
    private const int MaxOccurrences = 20;

    /// <summary>Groups the top-level exceptions of all sessions by fingerprint, most recent first.</summary>
    public static IReadOnlyList<ExceptionGroup> Group(IEnumerable<PeekSession> sessions) =>
        sessions
            .SelectMany(session => session.Events.OfType<ExceptionEvent>().Select(e => (Session: session, Event: e)))
            .GroupBy(x => x.Event.Fingerprint, StringComparer.Ordinal)
            .Select(group =>
            {
                var ordered = group.OrderByDescending(x => x.Event.Timestamp).ToList();
                var latest = ordered[0].Event;
                return new ExceptionGroup(
                    group.Key,
                    latest.ExceptionType,
                    latest.Message,
                    ordered.Count,
                    ordered[^1].Event.Timestamp,
                    latest.Timestamp,
                    latest.StackFrames.FirstOrDefault(f => f.IsApplicationCode) ?? (latest.StackFrames.Count > 0 ? latest.StackFrames[0] : null),
                    latest.StackFrames,
                    [.. ordered.Take(MaxOccurrences).Select(x => new ExceptionOccurrence(x.Session.Id, x.Event.Id, x.Event.Timestamp, x.Session.Title))]);
            })
            .OrderByDescending(g => g.LastSeen)
            .ToList();
}

internal static class SessionMapper
{
    public static readonly JsonSerializerOptions Json = CreateJsonOptions();

    public static SessionSummary ToSummary(PeekSession session)
    {
        var events = session.Events;
        var request = events.OfType<RequestEvent>().FirstOrDefault();

        return new SessionSummary(
            session.Id,
            session.Title,
            session.StartedAt,
            session.CompletedAt,
            session.IsCompleted,
            request?.Method,
            request?.Path,
            request?.StatusCode,
            request?.Duration.TotalMilliseconds,
            events.OfType<SqlCommandEvent>().Count(),
            events.OfType<ExceptionEvent>().Count(),
            session.Findings.Count);
    }

    public static SessionDetail ToDetail(PeekSession session) =>
        new(ToSummary(session), session.Events, session.Findings);

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
