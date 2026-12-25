using System.Diagnostics;
using LotusSound.Core.ViewModels;
using Serilog;

namespace LotusSound.App;

/// <summary>
/// Updates from inside the app. The installer runs only after its SHA-256 matched the published file (UpdateService);
/// it installs quietly for this user, keeps the data and opens Lotus Sound again (/relaunch=1).
/// </summary>
public static class Updater
{
    public static void Run(string installer)
    {
        Log.Information("Running the verified installer {Installer}", Path.GetFileName(installer));
        Process.Start(new ProcessStartInfo(installer, "/SILENT /relaunch=1") { UseShellExecute = true });
        Log.CloseAndFlush();
        Environment.Exit(0); // the installer replaces the files of this running app
    }

    /// <summary>When the app opens: check (at most every 20 h), then install by itself if the user chose so, or offer it.</summary>
    public static async Task CheckOnStartAsync(MaintenanceViewModel maintenance, Action<string, Func<Task>> offer)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8)); // let the app settle first
            if (!maintenance.DueForCheck(DateTimeOffset.UtcNow)) return;
            await maintenance.CheckAsync();
            if (maintenance.Available is not { } release) return;
            if (maintenance.AutoInstall && await maintenance.DownloadAsync() is { } path) { Run(path); return; }
            offer(release.Tag, async () => { if (await maintenance.DownloadAsync() is { } p) Run(p); });
        }
        catch (Exception ex) { Log.Warning(ex, "Automatic update check failed"); }
    }
}
