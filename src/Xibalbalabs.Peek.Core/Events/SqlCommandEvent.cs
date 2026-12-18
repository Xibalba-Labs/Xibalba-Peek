using Xibalbalabs.Peek.Sql;

namespace Xibalbalabs.Peek.Events;

/// <summary>A SQL command executed against a database.</summary>
public sealed record SqlCommandEvent : PeekEvent
{
    /// <summary>The command text exactly as sent to the database.</summary>
    public required string CommandText { get; init; }

    /// <summary>The command parameters.</summary>
    public IReadOnlyList<SqlParameterInfo> Parameters { get; init; } = [];

    /// <summary>Rows affected or returned, when the provider reports it.</summary>
    public long? RowsAffected { get; init; }

    /// <summary>Name of the <c>DbContext</c> type that issued the command, if any.</summary>
    public string? DbContextType { get; init; }

    /// <summary>Error message when the command failed, otherwise <see langword="null"/>.</summary>
    public string? Error { get; init; }

    /// <summary>The command text with each major clause on its own line.</summary>
    public string FormattedText => SqlFormatter.Format(CommandText);

    /// <summary>The formatted command with parameter values substituted in, ready to copy and run.</summary>
    public string TextWithParameters => SqlFormatter.Substitute(FormattedText, Parameters);

    /// <summary><see langword="true"/> when the command failed.</summary>
    public bool Failed => Error is not null;
}
