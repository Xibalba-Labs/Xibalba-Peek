namespace Xibalbalabs.Peek.Analysis;

/// <summary>How serious a finding is.</summary>
public enum FindingSeverity
{
    /// <summary>Informational.</summary>
    Info,

    /// <summary>Likely worth fixing.</summary>
    Warning,

    /// <summary>Almost certainly a problem.</summary>
    Critical,
}
