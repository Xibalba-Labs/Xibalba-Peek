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
