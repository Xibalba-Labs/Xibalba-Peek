using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Sessions;
using Xibalbalabs.Peek.Sql;

namespace Xibalbalabs.Peek.Analysis;

/// <summary>The executions of one query shape within a session.</summary>
internal sealed record QueryGroup(string Shape, IReadOnlyList<SqlCommandEvent> Events, int DistinctParameterSets)
{
    /// <summary>A short single-line sample of the query for messages.</summary>
    public string Snippet
    {
        get
        {
            var text = string.Join(' ', Events[0].CommandText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return text.Length <= 120 ? text : string.Concat(text.AsSpan(0, 120), "…");
        }
    }

    /// <summary>Same shape repeated at least <paramref name="threshold"/> times with differing parameters.</summary>
    public bool IsNPlusOne(int threshold) => Events.Count >= threshold && DistinctParameterSets >= 2;
}

internal static class QueryGrouping
{
    public static IReadOnlyList<QueryGroup> Group(PeekSession session) =>
        session.Events
            .OfType<SqlCommandEvent>()
            .Where(e => !e.Failed)
            .GroupBy(e => SqlNormalizer.Normalize(e.CommandText))
            .Select(g => new QueryGroup(g.Key, g.ToList(), g.Select(ParameterSignature).Distinct(StringComparer.Ordinal).Count()))
            .ToList();

    public static string ParameterSignature(SqlCommandEvent command) =>
        string.Join('|', command.Parameters.Select(p => $"{p.Name}={p.Value}"));
}
