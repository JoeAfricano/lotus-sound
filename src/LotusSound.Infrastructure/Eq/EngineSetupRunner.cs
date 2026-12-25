using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using LotusSound.Core.Elevation;
using Serilog;

namespace LotusSound.Infrastructure.Eq;

/// <summary>
/// Puts the Lotus Sound engine on one output, or takes it off, through the elevated helper (one administrator prompt per action).
/// The helper runs EngineSetup.exe from the app folder; EngineSetup keeps a backup of every value it changes and restores it.
/// </summary>
public sealed partial class EngineSetupRunner(string elevatedRequestsFolder, string elevatedExe, bool devInstance)
{
    [GeneratedRegex("^\\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\\}$")]
    private static partial Regex EndpointGuid();

    public static bool IsEndpointGuid(string value) => EndpointGuid().IsMatch(value);

    /// <summary>True when the engine files ship with this app (a build without the C++ part has none).</summary>
    public static bool Available => File.Exists(Path.Combine(AppContext.BaseDirectory, "engine", "EngineSetup.exe"))
        && File.Exists(Path.Combine(AppContext.BaseDirectory, "engine", "LotusSound.Engine.dll"));

    /// <summary>Asks for administrator once; false when refused or failed.</summary>
    public async Task<bool> RunAsync(bool install, string endpointGuid, CancellationToken cancellation)
    {
        if (!IsEndpointGuid(endpointGuid)) return false;
        Directory.CreateDirectory(elevatedRequestsFolder);
        var requestFile = Path.Combine(elevatedRequestsFolder, $"engine-{Guid.NewGuid():N}.json");
        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(new ElevatedRequest(install ? ElevatedCommands.EngineInstall : ElevatedCommands.EngineRemove, [endpointGuid]));
            await File.WriteAllBytesAsync(requestFile, json, cancellation);
            var args = $"--request \"{requestFile}\" --sha256 {Convert.ToHexString(SHA256.HashData(json))}" + (devInstance ? " --dev-instance" : "");
            using var p = Process.Start(new ProcessStartInfo(elevatedExe, args) { UseShellExecute = true, Verb = "runas" });
            if (p is null) return false;
            await p.WaitForExitAsync(cancellation);
            return p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // the user said no
        finally { try { File.Delete(requestFile); } catch (IOException) { } }
    }

    /// <summary>The elevated side: only a well-formed endpoint GUID, only EngineSetup.exe next to the helper.</summary>
    public static int RunFromHelper(bool install, IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 1 || !IsEndpointGuid(arguments[0])) return 2;
        var setup = Path.Combine(AppContext.BaseDirectory, "engine", "EngineSetup.exe");
        if (!File.Exists(setup)) return 4;
        using var p = Process.Start(new ProcessStartInfo(setup, $"{(install ? "install" : "remove")} {arguments[0]}")
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
        if (p is null) return 4;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Log.Information("EngineSetup {Action} {Endpoint}: exit {Code}\n{Output}", install ? "install" : "remove", arguments[0], p.ExitCode, output);
        return p.ExitCode == 0 ? 0 : 4;
    }
}
