using LotusSound.Core.Elevation;
using LotusSound.Infrastructure;
using LotusSound.Infrastructure.Logging;
using Serilog;

// Usage: LotusSound.Elevated --request <file.json> --sha256 <hex> [--dev-instance]
// Exit codes: 0 done, 2 rejected, 3 accepted but not implemented yet, 4 failed.
// M4 switches the Realtek jacks through its own console (no admin); the commands here arrive with the equalizer (M8).
var paths = AppPaths.Resolve(args.Contains("--dev-instance"));
LogSetup.Configure(paths.LogsFolder);
try
{
    var file = Arg("--request"); var hash = Arg("--sha256");
    if (file is null || hash is null) { Log.Warning("Elevated helper: missing --request/--sha256"); return 2; }
    var check = ElevatedCommands.Validate(file, hash, paths.ElevatedRequestsFolder, File.Exists(file) ? File.ReadAllBytes(file) : []);
    if (!check.Accepted)
    {
        Log.Warning("Elevated helper rejected {Command}: {Reason}", check.Request?.Command, check.Rejection);
        return 2;
    }
    Log.Information("Elevated helper accepted {Command}; not implemented yet", check.Request!.Command);
    return 3;
}
catch (Exception ex) { LogSetup.Error(ex, "Elevated helper failed"); return 4; }
finally { Log.CloseAndFlush(); }

string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
