using System.Text.Json;
using LotusSound.Core.Realtek;
using LotusSound.Infrastructure.Data;

namespace LotusSound.Infrastructure.Realtek;

/// <summary>The taught switch, kept as JSON in the settings table (key realtek.learned).</summary>
public sealed class SqliteLearnedRetaskStore(SqliteDatabase database) : ILearnedRetaskStore
{
    private const string Key = "realtek.learned";

    public LearnedRetask? Load()
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key=$k"; cmd.Parameters.AddWithValue("$k", Key);
        try
        {
            var learned = cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<LearnedRetask>(json) : null;
            // A lesson saved by another version (or damaged) is ignored: the user teaches again.
            return learned is { Device: not null, PageId: not null, SpeakersChoices: not null, HeadphonesChoices: not null, Speakers: not null, Headphones: not null } ? learned : null;
        }
        catch (JsonException) { return null; }
    }

    public void Save(LearnedRetask learned)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO settings VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=$v";
        cmd.Parameters.AddWithValue("$k", Key); cmd.Parameters.AddWithValue("$v", JsonSerializer.Serialize(learned));
        cmd.ExecuteNonQuery();
    }

    public void Clear()
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM settings WHERE key=$k"; cmd.Parameters.AddWithValue("$k", Key);
        cmd.ExecuteNonQuery();
    }
}
