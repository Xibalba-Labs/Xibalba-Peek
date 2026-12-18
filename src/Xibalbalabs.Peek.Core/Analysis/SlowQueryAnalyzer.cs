using System.Globalization;
using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Analysis;

/// <summary>Reports queries that took at least <see cref="PeekOptions.SlowQueryThreshold"/>, one finding per query shape.</summary>
public sealed class SlowQueryAnalyzer(IOptions<PeekOptions> options) : IFindingAnalyzer
{
    /// <inheritdoc />
    public IEnumerable<Finding> Analyze(PeekSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var threshold = options.Value.SlowQueryThreshold;

        foreach (var group in QueryGrouping.Group(session))
        {
            var slow = group.Events.Where(e => e.Duration >= threshold).ToList();
            if (slow.Count == 0)
            {
                continue;
            }

            var slowest = slow.Max(e => e.Duration);
            var extra = slow.Count > 1 ? string.Create(CultureInfo.InvariantCulture, $" ({slow.Count} slow executions)") : string.Empty;
            yield return new Finding
            {
                Kind = FindingKind.SlowQuery,
                Severity = slowest >= threshold * 5 ? FindingSeverity.Critical : FindingSeverity.Warning,
                Message = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Query took {slowest.TotalMilliseconds:0} ms (threshold {threshold.TotalMilliseconds:0} ms){extra}. Query: {group.Snippet}"),
                RelatedEventIds = [.. slow.Select(e => e.Id)],
            };
        }
    }
}
