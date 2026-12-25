using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LotusSound.Core.Elevation;
using LotusSound.Core.Eq;
using Microsoft.Win32;
using Serilog;

namespace LotusSound.Infrastructure.Eq;

/// <summary>
/// Equalizer APO on the real PC, read only from the registry (method in docs/research/apo-deteccao.md, no CLSID guessed):
/// the APO is registered on an output when one of its FxProperties effects is a DLL inside the APO install folder.
/// </summary>
public sealed class ApoHost(string elevatedRequestsFolder, string elevatedExe, bool devInstance) : IApoHost
{
    private const string ApoKey = @"SOFTWARE\EqualizerAPO";
    private const string RenderKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    private const string FxPrefix = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},";
    private const string DisableSysFx = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
    private const string DeviceDesc = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string InterfaceName = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";

    public ApoStatus Detect()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var apo = hklm.OpenSubKey(ApoKey);
        if (apo is null) return ApoStatus.Missing;
        var config = apo.GetValue("ConfigPath") as string;
        var install = apo.GetValue("InstallPath") as string ?? (config is null ? null : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(config)));
        if (config is null || install is null) return new(true, null, null, [], "no-config-path");
        return new(true, config, Version(install), Devices(hklm, install));
    }

    public bool CanWriteDirectly
    {
        get
        {
            if (Detect().ConfigPath is not { } folder || !Directory.Exists(folder)) return false;
            var probe = Path.Combine(folder, $".lotussound-{Guid.NewGuid():N}.tmp");
            try { File.WriteAllText(probe, ""); File.Delete(probe); return true; }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { return false; }
        }
    }

    public string? ReadConfig() => Read("config.txt");
    public string? ReadOurs() => Read(ApoConfig.FileName);

    private string? Read(string name)
    {
        if (Detect().ConfigPath is not { } folder) return null;
        var path = Path.Combine(folder, name);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public async Task<ApoWriteOutcome> WriteAsync(string ours, string config, bool mayElevate, CancellationToken cancellation)
    {
        if (Detect().ConfigPath is not { } folder) return ApoWriteOutcome.Failed;
        try
        {
            Directory.CreateDirectory(folder); // APO never opened: create what is missing instead of failing
            AtomicWrite(Path.Combine(folder, ApoConfig.FileName), ours);
            AtomicWrite(Path.Combine(folder, "config.txt"), config);
            return ApoWriteOutcome.Written;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            Log.Information("Equalizer APO folder not writable without administrator: {Message}", e.Message);
        }
        if (!mayElevate) return ApoWriteOutcome.Refused;
        return await Elevated(ours, config, cancellation);
    }

    /// <summary>Temporary file in the same folder, then rename over the old one: the APO never reads half a file.</summary>
    public static void AtomicWrite(string path, string text)
    {
        var temp = path + ".lotussound.tmp";
        File.WriteAllText(temp, text, new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }

    private async Task<ApoWriteOutcome> Elevated(string ours, string config, CancellationToken cancellation)
    {
        Directory.CreateDirectory(elevatedRequestsFolder);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var oursFile = Path.Combine(elevatedRequestsFolder, $"apo-{stamp}-ours.txt");
        var configFile = Path.Combine(elevatedRequestsFolder, $"apo-{stamp}-config.txt");
        var requestFile = Path.Combine(elevatedRequestsFolder, $"apo-{stamp}.json");
        try
        {
            await File.WriteAllTextAsync(oursFile, ours, cancellation);
            await File.WriteAllTextAsync(configFile, config, cancellation);
            var json = JsonSerializer.SerializeToUtf8Bytes(new ElevatedRequest(ElevatedCommands.WriteApoConfig, [oursFile, configFile]));
            await File.WriteAllBytesAsync(requestFile, json, cancellation);
            var args = $"--request \"{requestFile}\" --sha256 {Convert.ToHexString(SHA256.HashData(json))}" + (devInstance ? " --dev-instance" : "");
            using var p = Process.Start(new ProcessStartInfo(elevatedExe, args) { UseShellExecute = true, Verb = "runas" });
            if (p is null) return ApoWriteOutcome.Failed;
            await p.WaitForExitAsync(cancellation);
            return p.ExitCode == 0 ? ApoWriteOutcome.Written : ApoWriteOutcome.Failed;
        }
        catch (System.ComponentModel.Win32Exception) { return ApoWriteOutcome.Refused; } // the user said no to the administrator prompt
        finally
        {
            foreach (var f in new[] { oursFile, configFile, requestFile }) try { File.Delete(f); } catch (IOException) { }
        }
    }

    private static string? Version(string install)
    {
        foreach (var name in new[] { "EqualizerAPO.dll", "Editor.exe" })
        {
            var path = Path.Combine(install, name);
            if (File.Exists(path)) return FileVersionInfo.GetVersionInfo(path).ProductVersion;
        }
        return null;
    }

    private static List<ApoDevice> Devices(RegistryKey hklm, string install)
    {
        var result = new List<ApoDevice>();
        using var render = hklm.OpenSubKey(RenderKey);
        if (render is null) return result;
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(install)) + Path.DirectorySeparatorChar;
        foreach (var id in render.GetSubKeyNames())
        {
            using var key = render.OpenSubKey(id);
            if (key?.GetValue("DeviceState") is not int state || state != 1) continue; // active outputs only
            using var props = key.OpenSubKey("Properties");
            using var fx = key.OpenSubKey("FxProperties");
            var name = $"{props?.GetValue(DeviceDesc)} ({props?.GetValue(InterfaceName)})";
            var registered = fx is not null && fx.GetValueNames().Where(n => n.StartsWith(FxPrefix, StringComparison.OrdinalIgnoreCase))
                .Select(n => fx.GetValue(n) as string).Any(clsid => clsid is not null && InFolder(hklm, clsid, folder));
            var disabled = (props?.GetValue(DisableSysFx) ?? fx?.GetValue(DisableSysFx)) is int d && d == 1;
            result.Add(new ApoDevice("{0.0.0.00000000}." + id, name, registered, !disabled, id.Trim('{', '}')));
        }
        return result;
    }

    private static bool InFolder(RegistryKey hklm, string clsid, string folder)
    {
        using var server = hklm.OpenSubKey($@"SOFTWARE\Classes\CLSID\{clsid}\InprocServer32");
        return server?.GetValue(null) is string dll && Path.GetFullPath(Environment.ExpandEnvironmentVariables(dll)).StartsWith(folder, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The elevated helper side of write-apo-config: the target folder comes from the registry, never from the request.</summary>
    public static int WriteFromHelper(IReadOnlyList<string> arguments, string requestsFolder)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var apo = hklm.OpenSubKey(ApoKey);
        if (apo?.GetValue("ConfigPath") is not string folder || arguments.Count != 2) return 2;
        var allowed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(requestsFolder)) + Path.DirectorySeparatorChar;
        if (arguments.Any(a => !Path.GetFullPath(a).StartsWith(allowed, StringComparison.OrdinalIgnoreCase))) return 2;
        // Plain files only: a link in the user's folder must not make the elevated side read something else.
        if (arguments.Any(a => !File.Exists(a) || File.GetAttributes(a).HasFlag(FileAttributes.ReparsePoint))) return 2;
        Directory.CreateDirectory(folder);
        var configPath = Path.Combine(folder, "config.txt");
        var current = File.Exists(configPath) ? File.ReadAllText(configPath) : "";
        var wanted = File.ReadAllText(arguments[1]);
        // config.txt may only gain or lose our Include line; any other change is refused.
        if (wanted != current && wanted != ApoConfig.WithInclude(current) && ApoConfig.WithInclude(wanted) != current) return 2;
        AtomicWrite(Path.Combine(folder, ApoConfig.FileName), File.ReadAllText(arguments[0]));
        if (wanted != current) AtomicWrite(configPath, wanted);
        return 0;
    }
}

/// <summary>Dev instance and screen tests: an Equalizer APO "installed" in a folder of the dev data (nothing real is touched).</summary>
public sealed class FakeApoHost(string root) : IApoHost
{
    private string Config => Path.Combine(root, "config");

    public ApoStatus Detect() => new(true, Config, "1.4.2 (teste)",
        [new("{0.0.0.00000000}.{fake-speakers}", "Alto-falantes (Realtek(R) Audio)", true, true, "fake-speakers")]);

    public bool CanWriteDirectly => true;
    public string? ReadConfig() => Read("config.txt");
    public string? ReadOurs() => Read(ApoConfig.FileName);
    private string? Read(string n) => File.Exists(Path.Combine(Config, n)) ? File.ReadAllText(Path.Combine(Config, n)) : null;

    public Task<ApoWriteOutcome> WriteAsync(string ours, string config, bool mayElevate, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Config);
        ApoHost.AtomicWrite(Path.Combine(Config, ApoConfig.FileName), ours);
        ApoHost.AtomicWrite(Path.Combine(Config, "config.txt"), config);
        return Task.FromResult(ApoWriteOutcome.Written);
    }
}
