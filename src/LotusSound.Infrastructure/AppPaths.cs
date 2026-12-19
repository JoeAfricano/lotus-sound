namespace LotusSound.Infrastructure;

/// <summary>
/// Where Lotus Sound keeps its data. Installed app: %LOCALAPPDATA%\LotusSound. The development instance
/// (--dev-instance) uses %LOCALAPPDATA%\LotusSound-Dev so screen tests never touch the real data.
/// LOTUSSOUND_DATA_DIR overrides both (tests).
/// </summary>
public sealed record AppPaths(string Root)
{
    public string DatabasePath => Path.Combine(Root, "lotussound.db");
    public string LogsFolder => Path.Combine(Root, "Logs");
    public string BackupsFolder => Path.Combine(Root, "backups");
    public string ElevatedRequestsFolder => Path.Combine(Root, "elevated");

    public static AppPaths Resolve(bool devInstance)
    {
        var overridden = Environment.GetEnvironmentVariable("LOTUSSOUND_DATA_DIR");
        var root = !string.IsNullOrWhiteSpace(overridden) ? overridden
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), devInstance ? "LotusSound-Dev" : "LotusSound");
        Directory.CreateDirectory(root);
        return new AppPaths(root);
    }
}
