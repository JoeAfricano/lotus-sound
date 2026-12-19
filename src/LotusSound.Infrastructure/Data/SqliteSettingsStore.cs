using LotusSound.Core.Abstractions;

namespace LotusSound.Infrastructure.Data;

public sealed class SqliteSettingsStore(SqliteDatabase database) : ISettingsStore
{
    public string? Get(string key)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key=$k"; cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void Set(string key, string value)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO settings VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=$v";
        cmd.Parameters.AddWithValue("$k", key); cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }
}
