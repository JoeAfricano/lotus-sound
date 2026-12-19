using Microsoft.Data.Sqlite;

namespace LotusSound.Infrastructure.Data;

public sealed record Migration(int Version, string Sql);

/// <summary>
/// One SQLite file in %LOCALAPPDATA%\LotusSound with versioned migrations (PRAGMA user_version), applied in a
/// transaction each, the way the Lotus journal does it. A newer schema than the app knows is refused, never rewritten.
/// Tables arrive with the milestone that uses them (v1 M0: settings, operation_journal, events_log; v2 M2: port_declarations, port_layout).
/// </summary>
public sealed class SqliteDatabase(string path)
{
    public static readonly IReadOnlyList<Migration> Migrations =
    [
        new(1, """
            CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE operation_journal(
                id TEXT PRIMARY KEY, created_at TEXT NOT NULL, module TEXT NOT NULL, kind TEXT NOT NULL, target TEXT NOT NULL,
                before_json TEXT NOT NULL, after_json TEXT, status TEXT NOT NULL, verification_state TEXT, evidence_json TEXT,
                reverted_at TEXT, error TEXT);
            CREATE INDEX operation_journal_status ON operation_journal(status);
            CREATE TABLE events_log(id INTEGER PRIMARY KEY AUTOINCREMENT, created_at TEXT NOT NULL, level TEXT NOT NULL,
                source TEXT NOT NULL, message TEXT NOT NULL, data_json TEXT);
            """),
        new(2, """
            CREATE TABLE port_declarations(jack_key TEXT PRIMARY KEY, role TEXT NOT NULL, updated_at TEXT NOT NULL);
            CREATE TABLE port_layout(id INTEGER PRIMARY KEY CHECK(id = 1), layout TEXT NOT NULL);
            """),
    ];

    public static int LatestVersion => Migrations[^1].Version;
    public string Path { get; } = path;
    private bool migrated;
    private readonly Lock gate = new();

    public SqliteConnection Open()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path, Pooling = false }.ToString());
        try
        {
            db.Open();
            using (var pragma = db.CreateCommand()) { pragma.CommandText = "PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON;"; pragma.ExecuteNonQuery(); }
            lock (gate) { if (!migrated) { Migrate(db); migrated = true; } }
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    public int ReadVersion()
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "PRAGMA user_version"; return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void Migrate(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "PRAGMA user_version";
        var version = Convert.ToInt32(cmd.ExecuteScalar());
        if (version > LatestVersion) throw new InvalidDataException($"Database schema {version} is newer than this Lotus Sound ({LatestVersion}).");
        foreach (var migration in Migrations.Where(m => m.Version > version))
        {
            using var tx = db.BeginTransaction();
            cmd.Transaction = tx;
            cmd.CommandText = migration.Sql + $"\nPRAGMA user_version={migration.Version};";
            cmd.ExecuteNonQuery();
            tx.Commit();
            cmd.Transaction = null;
        }
    }
}
