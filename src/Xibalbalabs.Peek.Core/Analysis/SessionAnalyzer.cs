using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Analysis;

/// <summary>Runs every registered <see cref="IFindingAnalyzer"/> over a session and attaches the findings.</summary>
public sealed class SessionAnalyzer(IEnumerable<IFindingAnalyzer> analyzers)
{
    private readonly IFindingAnalyzer[] _analyzers = [.. analyzers];

    /// <summary>
    /// Analyzes <paramref name="session"/> and adds the findings to it. A failing analyzer is skipped
    /// so one bug cannot hide the others' results.
    /// </summary>
    public void Analyze(PeekSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        foreach (var analyzer in _analyzers)
        {
            List<Finding> findings;
#pragma warning disable CA1031 // An analyzer bug must not break capture or hide other findings.
            try
            {
                findings = analyzer.Analyze(session).ToList();
            }
            catch (Exception)
            {
                continue;
            }
#pragma warning restore CA1031

            foreach (var finding in findings)
            {
                session.AddFinding(finding);
            }
        }
    }
}
