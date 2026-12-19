using System.Globalization;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;
using Microsoft.Data.Sqlite;

namespace LotusSound.Infrastructure.Data;

/// <summary>operation_journal in SQLite. Storage only; the rules are in Core's OperationJournal.</summary>
public sealed class SqliteOperationStore(SqliteDatabase database) : IOperationStore
{
    private const string Columns = "id, created_at, module, kind, target, before_json, after_json, status, verification_state, evidence_json, reverted_at, error";

    public void Insert(OperationRecord record)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = $"INSERT INTO operation_journal({Columns}) VALUES($id,$created,$module,$kind,$target,$before,$after,$status,$state,$evidence,$reverted,$error)";
        Bind(cmd, record); cmd.ExecuteNonQuery();
    }

    public void Update(OperationRecord record)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "UPDATE operation_journal SET after_json=$after, status=$status, verification_state=$state, evidence_json=$evidence, reverted_at=$reverted, error=$error WHERE id=$id";
        Bind(cmd, record);
        if (cmd.ExecuteNonQuery() != 1) throw new KeyNotFoundException($"Operation {record.Id} not found.");
    }

    public OperationRecord? Get(Guid id)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT {Columns} FROM operation_journal WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id.ToString());
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public IReadOnlyList<OperationRecord> List(int limit = 200)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT {Columns} FROM operation_journal ORDER BY created_at DESC, rowid DESC LIMIT $limit";
        cmd.Parameters.AddWithValue("$limit", limit);
        using var reader = cmd.ExecuteReader(); var list = new List<OperationRecord>();
        while (reader.Read()) list.Add(Read(reader));
        return list;
    }

    private static void Bind(SqliteCommand cmd, OperationRecord r)
    {
        cmd.Parameters.AddWithValue("$id", r.Id.ToString());
        cmd.Parameters.AddWithValue("$created", r.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$module", r.Module);
        cmd.Parameters.AddWithValue("$kind", r.Kind);
        cmd.Parameters.AddWithValue("$target", r.Target);
        cmd.Parameters.AddWithValue("$before", r.BeforeJson);
        cmd.Parameters.AddWithValue("$after", (object?)r.AfterJson ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$status", r.Status.ToString());
        cmd.Parameters.AddWithValue("$state", (object?)r.VerificationState?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$evidence", (object?)r.EvidenceJson ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$reverted", (object?)r.RevertedAt?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$error", (object?)r.Error ?? DBNull.Value);
    }

    private static OperationRecord Read(SqliteDataReader x) => new(
        Guid.Parse(x.GetString(0)),
        DateTimeOffset.Parse(x.GetString(1), CultureInfo.InvariantCulture),
        x.GetString(2), x.GetString(3), x.GetString(4), x.GetString(5),
        x.IsDBNull(6) ? null : x.GetString(6),
        Enum.Parse<OperationStatus>(x.GetString(7)),
        x.IsDBNull(8) ? null : Enum.Parse<CheckState>(x.GetString(8)),
        x.IsDBNull(9) ? null : x.GetString(9),
        x.IsDBNull(10) ? null : DateTimeOffset.Parse(x.GetString(10), CultureInfo.InvariantCulture),
        x.IsDBNull(11) ? null : x.GetString(11));
}
