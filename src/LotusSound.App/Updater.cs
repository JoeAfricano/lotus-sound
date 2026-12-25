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
        // A development instance never replaces the installed Lotus Sound.
        if (Environment.GetCommandLineArgs().Contains("--dev-instance")) { Log.Information("Update install skipped (development instance)"); return; }
        Log.Information("Running the verified installer {Installer}", Path.GetFileName(installer));
        Process.Start(new ProcessStartInfo(installer, "/SILENT /relaunch=1") { UseShellExecute = true });
        Log.CloseAndFlush();
        Environment.Exit(0); // the installer replaces the files of this running app
    }

    /// <summary>
    /// Like the Lotus: a quiet check a little after the app opens and every 12 h while it stays open (also in the tray).
    /// Found: the window offers it (dot + bar), or announces the automatic install when the user turned that on.
    /// </summary>
    public static async Task CheckLoopAsync(MaintenanceViewModel maintenance, MainWindow window)
    {
        await Task.Delay(TimeSpan.FromSeconds(8)); // let the app settle first
        string? offered = null;
        // Development instance pretending to be older (LOTUSSOUND_PRETEND_VERSION): check right away to show the flow.
        var force = Environment.GetCommandLineArgs().Contains("--dev-instance") && Environment.GetEnvironmentVariable("LOTUSSOUND_PRETEND_VERSION") is not null;
        for (;;)
        {
            try
            {
                if (force || maintenance.DueForCheck(DateTimeOffset.UtcNow)) { force = false; await maintenance.CheckAsync(); }
                if (maintenance.Available is { } release && release.Tag != offered)
                {
                    async Task Install() { if (await maintenance.DownloadAsync() is { } p) Run(p); }
                    if (!maintenance.AutoInstall) { window.OfferUpdate(MaintenanceViewModel.DisplayTag(release.Tag), Install); offered = release.Tag; }
                    else if (await window.AnnounceAutoInstallAsync(MaintenanceViewModel.DisplayTag(release.Tag), Install)) offered = release.Tag; // false: full screen, later
                }
            }
            catch (Exception ex) { Log.Warning(ex, "Automatic update check failed"); }
            await Task.Delay(TimeSpan.FromMinutes(30)); // cheap: DueForCheck reads one setting; the network only every 12 h
        }
    }
}
