using System.Collections.Concurrent;
using Npgsql;
using Wolverine;

namespace Sentra.Tests.Shared;

/// <summary>
/// The inbox row of the message being handled, read right after each commit of a module's unit of work: its status, and
/// the transaction that last wrote it (Postgres' <c>xmin</c>). A commit that marks the message in its own transaction
/// (ADR 0021) leaves it "Handled", written by the same transaction as the rows it stored.
/// </summary>
internal sealed class InboxAtCommit(string connectionString, string wolverineSchema)
{
    private readonly ConcurrentQueue<(object Message, InboxRow Row)> _seen = new();

    /// <summary>The inbox rows seen after the commits made while handling a message that matches.</summary>
    public IReadOnlyList<InboxRow> RowsOf(Func<object, bool> handled) =>
        [.. _seen.Where(seen => handled(seen.Message)).Select(seen => seen.Row)];

    /// <summary>Reads the inbox row of the envelope being handled, if a message is being handled.</summary>
    public async Task RecordAsync(IMessageContext context, CancellationToken ct)
    {
        if (context.Envelope is not { Message: { } message } envelope)
        {
            return;
        }

        var rows = await ReadAsync($"select status, xmin::text from {wolverineSchema}.wolverine_incoming_envelopes where id = @value", envelope.Id, ct);
        _seen.Enqueue((message, rows.SingleOrDefault() ?? new InboxRow("none", "none")));
    }

    /// <summary>The transaction that last wrote the row whose column has this value.</summary>
    public async Task<string> TransactionOfAsync(string table, string column, Guid value, CancellationToken ct) =>
        (await ReadAsync($"select '', xmin::text from {table} where {column} = @value", value, ct)).Single().Transaction;

    private async Task<IReadOnlyList<InboxRow>> ReadAsync(string sql, Guid value, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("value", value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<InboxRow>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new InboxRow(reader.GetString(0), reader.GetString(1)));
        }

        return rows;
    }
}

/// <summary>An inbox row's status, and the transaction that last wrote it.</summary>
internal sealed record InboxRow(string Status, string Transaction);
