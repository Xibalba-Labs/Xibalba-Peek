using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Analysis;

/// <summary>Inspects a completed session and reports problems in it.</summary>
public interface IFindingAnalyzer
{
    /// <summary>Returns the findings for <paramref name="session"/>, or nothing when it looks healthy.</summary>
    IEnumerable<Finding> Analyze(PeekSession session);
}
