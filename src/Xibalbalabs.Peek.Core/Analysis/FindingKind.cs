namespace Xibalbalabs.Peek.Analysis;

/// <summary>The kind of problem an analyzer detected.</summary>
public enum FindingKind
{
    /// <summary>The same query shape ran many times in one session.</summary>
    NPlusOne,

    /// <summary>An identical query with identical parameters ran more than once.</summary>
    DuplicateQuery,

    /// <summary>A query exceeded the slow-query threshold.</summary>
    SlowQuery,

    /// <summary>A session issued more queries than the configured limit.</summary>
    TooManyQueries,
}
