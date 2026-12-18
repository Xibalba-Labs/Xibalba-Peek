using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Pipeline;
using Xibalbalabs.Peek.Redaction;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.EntityFrameworkCore;

/// <summary>
/// Records every command EF Core executes as a <see cref="SqlCommandEvent"/>. Commands run inside
/// a captured request join that request's session; commands outside any request get their own
/// short session. Capture never throws into the application.
/// </summary>
/// <remarks>
/// For queries the duration covers the time until the reader is opened, not the time spent
/// enumerating results.
/// </remarks>
public sealed class PeekDbCommandInterceptor(
    IPeekSink sink,
    ISessionStore store,
    IPeekBroadcaster broadcaster,
    Redactor redactor) : DbCommandInterceptor
{
    private const int MaxValueLength = 256;

    /// <inheritdoc />
    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Record(command, eventData, rowsAffected: null, error: null);
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData, rowsAffected: null, error: null);
        return new ValueTask<DbDataReader>(result);
    }

    /// <inheritdoc />
    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Record(command, eventData, result, error: null);
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData, result, error: null);
        return new ValueTask<int>(result);
    }

    /// <inheritdoc />
    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        Record(command, eventData, rowsAffected: null, error: null);
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<object?> ScalarExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData, rowsAffected: null, error: null);
        return new ValueTask<object?>(result);
    }

    /// <inheritdoc />
    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        Record(command, eventData, rowsAffected: null, error: eventData.Exception.Message);
    }

    /// <inheritdoc />
    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Record(command, eventData, rowsAffected: null, error: eventData.Exception.Message);
        return Task.CompletedTask;
    }

#pragma warning disable CA1031 // Diagnostics capture must never break the application's database call.
    private void Record(DbCommand command, CommandEndEventData eventData, long? rowsAffected, string? error)
    {
        try
        {
            var contextName = eventData.Context?.GetType().Name;
            var session = PeekScope.Current;
            var synthetic = session is null;
            if (session is null)
            {
                session = new PeekSession(contextName is null ? "SQL (no request)" : $"SQL (no request) · {contextName}");
                store.Add(session);
                broadcaster.Publish(new PeekUpdate(PeekUpdateKind.SessionStarted, session.Id));
            }

            sink.TryWrite(new SqlCommandEvent
            {
                SessionId = session.Id,
                Timestamp = eventData.StartTime,
                Duration = eventData.Duration,
                CommandText = command.CommandText,
                Parameters = ReadParameters(command),
                RowsAffected = rowsAffected,
                DbContextType = contextName,
                Error = error,
            });

            if (synthetic)
            {
                session.Complete();
                broadcaster.Publish(new PeekUpdate(PeekUpdateKind.SessionCompleted, session.Id));
            }
        }
        catch (Exception)
        {
            // Intentionally swallowed.
        }
    }
#pragma warning restore CA1031

    private List<SqlParameterInfo> ReadParameters(DbCommand command)
    {
        var parameters = new List<SqlParameterInfo>(command.Parameters.Count);
        foreach (DbParameter parameter in command.Parameters)
        {
            var name = parameter.ParameterName;
            parameters.Add(new SqlParameterInfo(
                name,
                redactor.RedactParameter(name, Format(parameter.Value)),
                parameter.DbType.ToString()));
        }

        return parameters;
    }

    private static string? Format(object? value) => value switch
    {
        null or DBNull => null,
        byte[] bytes => $"byte[{bytes.Length}]",
        IFormattable formattable => Truncate(formattable.ToString(null, CultureInfo.InvariantCulture)),
        _ => Truncate(value.ToString() ?? string.Empty),
    };

    private static string Truncate(string text) =>
        text.Length <= MaxValueLength ? text : string.Concat(text.AsSpan(0, MaxValueLength), "…");
}
