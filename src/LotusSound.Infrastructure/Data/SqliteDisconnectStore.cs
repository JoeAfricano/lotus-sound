using System.Globalization;
using LotusSound.Core.Health;

namespace LotusSound.Infrastructure.Data;

/// <summary>Drops go to events_log (source "disconnect"), kept for 30 days.</summary>
public sealed class SqliteDisconnectStore(SqliteDatabase database) : IDisconnectStore
{
    private const string Source = "disconnect";

    public void Add(DisconnectEvent e)
    {
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO events_log(created_at, level, source, message, data_json) VALUES($at, 'info', $source, $device, $kind);
            DELETE FROM events_log WHERE source = $source AND created_at < $old;
            """;
        cmd.Parameters.AddWithValue("$at", e.At.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$source", Source);
        cmd.Parameters.AddWithValue("$device", e.Device);
        cmd.Parameters.AddWithValue("$kind", e.Kind);
        cmd.Parameters.AddWithValue("$old", e.At.ToUniversalTime().AddDays(-30).ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<DisconnectEvent> Since(DateTimeOffset from)
    {
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT created_at, message, data_json FROM events_log WHERE source = $source AND created_at >= $from ORDER BY created_at";
        cmd.Parameters.AddWithValue("$source", Source);
        cmd.Parameters.AddWithValue("$from", from.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        using var r = cmd.ExecuteReader();
        var list = new List<DisconnectEvent>();
        while (r.Read()) list.Add(new DisconnectEvent(DateTimeOffset.Parse(r.GetString(0), CultureInfo.InvariantCulture), r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2)));
        return list;
    }
}
