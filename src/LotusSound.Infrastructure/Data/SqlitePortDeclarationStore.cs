using System.Globalization;
using LotusSound.Core.Connections;

namespace LotusSound.Infrastructure.Data;

/// <summary>The assistant's answers. Lotus Sound data only: nothing in Windows changes when they are saved.</summary>
public sealed class SqlitePortDeclarationStore(SqliteDatabase database) : IPortDeclarationStore
{
    public IReadOnlyDictionary<string, DeviceRole> Load()
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT jack_key, role FROM port_declarations";
        using var reader = cmd.ExecuteReader(); var result = new Dictionary<string, DeviceRole>();
        while (reader.Read()) if (Enum.TryParse<DeviceRole>(reader.GetString(1), out var role)) result[reader.GetString(0)] = role;
        return result;
    }

    public void Save(string jackKey, DeviceRole? role)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        if (role is null) cmd.CommandText = "DELETE FROM port_declarations WHERE jack_key=$key";
        else
        {
            cmd.CommandText = "INSERT INTO port_declarations VALUES($key,$role,$at) ON CONFLICT(jack_key) DO UPDATE SET role=$role, updated_at=$at";
            cmd.Parameters.AddWithValue("$role", role.Value.ToString());
            cmd.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        }
        cmd.Parameters.AddWithValue("$key", jackKey);
        cmd.ExecuteNonQuery();
    }

    public string? LoadLayout()
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT layout FROM port_layout WHERE id=1";
        return cmd.ExecuteScalar() as string;
    }

    public void SaveLayout(string? layout)
    {
        using var db = database.Open(); using var cmd = db.CreateCommand();
        if (layout is null) cmd.CommandText = "DELETE FROM port_layout";
        else { cmd.CommandText = "INSERT INTO port_layout VALUES(1,$layout) ON CONFLICT(id) DO UPDATE SET layout=$layout"; cmd.Parameters.AddWithValue("$layout", layout); }
        cmd.ExecuteNonQuery();
    }
}
