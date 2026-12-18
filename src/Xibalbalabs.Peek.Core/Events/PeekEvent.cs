using System.Text.Json.Serialization;

namespace Xibalbalabs.Peek.Events;

/// <summary>Base type for everything Peek captures during a session.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RequestEvent), "request")]
[JsonDerivedType(typeof(SqlCommandEvent), "sql")]
[JsonDerivedType(typeof(ExceptionEvent), "exception")]
public abstract record PeekEvent
{
    /// <summary>Unique identifier of this event.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Identifier of the session this event belongs to.</summary>
    public Guid SessionId { get; init; }

    /// <summary>UTC time at which the captured operation started.</summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>How long the captured operation took.</summary>
    [JsonIgnore]
    public TimeSpan Duration { get; init; }

    /// <summary><see cref="Duration"/> in milliseconds, the form used by the JSON API.</summary>
    public double DurationMs => Duration.TotalMilliseconds;
}
