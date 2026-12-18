using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Analysis;

/// <summary>Reports sessions that issued more than <see cref="PeekOptions.MaxQueriesPerRequest"/> SQL commands.</summary>
public sealed class TooManyQueriesAnalyzer(IOptions<PeekOptions> options) : IFindingAnalyzer
{
    /// <inheritdoc />
    public IEnumerable<Finding> Analyze(PeekSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var limit = options.Value.MaxQueriesPerRequest;
        var count = session.Events.OfType<SqlCommandEvent>().Count();

        if (count > limit)
        {
            yield return new Finding
            {
                Kind = FindingKind.TooManyQueries,
                Severity = FindingSeverity.Warning,
                Message = $"This request ran {count} SQL commands (limit {limit}).",
            };
        }
    }
}
