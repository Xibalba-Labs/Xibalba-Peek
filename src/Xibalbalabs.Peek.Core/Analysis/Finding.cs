namespace Xibalbalabs.Peek.Analysis;

/// <summary>A problem detected by an analyzer in a session.</summary>
public sealed record Finding
{
    /// <summary>The kind of problem.</summary>
    public required FindingKind Kind { get; init; }

    /// <summary>How serious the problem is.</summary>
    public FindingSeverity Severity { get; init; } = FindingSeverity.Warning;

    /// <summary>Human-readable explanation.</summary>
    public required string Message { get; init; }

    /// <summary>Identifiers of the events that caused the finding.</summary>
    public IReadOnlyList<Guid> RelatedEventIds { get; init; } = [];
}
