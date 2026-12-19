using LotusSound.Infrastructure.Data;
using Microsoft.Data.Sqlite;

namespace LotusSound.Tests;

public class DatabaseTests
{
    private static string NewPath() => Path.Combine(Path.GetTempPath(), "lotussound-tests", Guid.NewGuid() + ".db");

    [Fact]
    public void New_database_reaches_the_latest_schema_with_the_M0_tables()
    {
        var db = new SqliteDatabase(NewPath());
        Assert.Equal(SqliteDatabase.LatestVersion, db.ReadVersion());
        using var c = db.Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name";
        using var r = cmd.ExecuteReader(); var names = new List<string>();
        while (r.Read()) names.Add(r.GetString(0));
        Assert.Contains("operation_journal", names);
        Assert.Contains("settings", names);
        Assert.Contains("events_log", names);
    }

    [Fact]
    public void Reopening_keeps_data_and_does_not_migrate_again()
    {
        var path = NewPath();
        using (var c = new SqliteDatabase(path).Open()) { using var cmd = c.CreateCommand(); cmd.CommandText = "INSERT INTO settings VALUES('language','pt-BR')"; cmd.ExecuteNonQuery(); }
        using var again = new SqliteDatabase(path).Open(); using var q = again.CreateCommand();
        q.CommandText = "SELECT value FROM settings WHERE key='language'";
        Assert.Equal("pt-BR", q.ExecuteScalar());
    }

    [Fact]
    public void A_newer_schema_is_refused_not_rewritten()
    {
        var path = NewPath(); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var raw = new SqliteConnection($"Data Source={path};Pooling=False")) { raw.Open(); using var cmd = raw.CreateCommand(); cmd.CommandText = "PRAGMA user_version=99"; cmd.ExecuteNonQuery(); }
        Assert.Throws<InvalidDataException>(() => new SqliteDatabase(path).Open());
    }

    [Fact]
    public void Migration_versions_are_increasing()
    {
        var versions = SqliteDatabase.Migrations.Select(m => m.Version).ToList();
        Assert.Equal(versions.Order(), versions);
        Assert.Equal(versions.Count, versions.Distinct().Count());
    }
}
