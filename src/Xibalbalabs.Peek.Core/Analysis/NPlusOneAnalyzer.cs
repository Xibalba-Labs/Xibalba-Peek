using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Analysis;

/// <summary>
/// Reports the same query shape executed many times with different parameters, the signature of
/// an N+1 problem. The threshold is <see cref="PeekOptions.NPlusOneThreshold"/>.
/// </summary>
public sealed class NPlusOneAnalyzer(IOptions<PeekOptions> options) : IFindingAnalyzer
{
    /// <inheritdoc />
    public IEnumerable<Finding> Analyze(PeekSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var threshold = options.Value.NPlusOneThreshold;

        foreach (var group in QueryGrouping.Group(session).Where(g => g.IsNPlusOne(threshold)))
        {
            yield return new Finding
            {
                Kind = FindingKind.NPlusOne,
                Severity = group.Events.Count >= threshold * 4 ? FindingSeverity.Critical : FindingSeverity.Warning,
                Message = $"The same query ran {group.Events.Count} times with different parameters (possible N+1). "
                    + $"Consider Include(), a join, or loading the data in a single query. Query: {group.Snippet}",
                RelatedEventIds = [.. group.Events.Select(e => e.Id)],
            };
        }
    }
}
