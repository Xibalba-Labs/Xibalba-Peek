using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Analysis;

/// <summary>
/// Reports identical queries (same text and same parameter values) executed more than once.
/// Shapes already reported as N+1 are skipped.
/// </summary>
public sealed class DuplicateQueryAnalyzer(IOptions<PeekOptions> options) : IFindingAnalyzer
{
    /// <inheritdoc />
    public IEnumerable<Finding> Analyze(PeekSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var threshold = options.Value.NPlusOneThreshold;

        foreach (var shape in QueryGrouping.Group(session).Where(g => !g.IsNPlusOne(threshold)))
        {
            var duplicates = shape.Events
                .GroupBy(e => QueryGrouping.ParameterSignature(e), StringComparer.Ordinal)
                .Where(g => g.Count() >= 2);

            foreach (var duplicate in duplicates)
            {
                yield return new Finding
                {
                    Kind = FindingKind.DuplicateQuery,
                    Severity = FindingSeverity.Warning,
                    Message = $"This exact query ran {duplicate.Count()} times with the same parameters; "
                        + $"reuse or cache the result. Query: {shape.Snippet}",
                    RelatedEventIds = [.. duplicate.Select(e => e.Id)],
                };
            }
        }
    }
}
