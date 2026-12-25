using System.Diagnostics;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using Microsoft.Win32;
using Serilog;

namespace LotusSound.Infrastructure.Eq;

/// <summary>
/// The Lotus Sound engine (src/LotusSound.Engine) as the equalizer's backend. The app keeps the same Equalizer APO style text
/// (LotusSound.txt + config.txt with the Include line meaning "on") in the engine folder, and turns it into the engine's
/// settings file for the chosen output. Detection only reads the registry; the folder is writable by the user (set at install),
/// so nothing here needs administrator.
/// </summary>
public sealed class EngineHost(string folder) : IApoHost, IEngineExtras
{
    private const string RenderKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    private const string EndpointEffects = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},15";
    private const string DisableSysFx = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
    private const string DeviceDesc = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string InterfaceName = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LotusSound", "engine");

    /// <summary>The engine DLL registered on this PC (path), or null.</summary>
    public static string? RegisteredDll()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var server = hklm.OpenSubKey($@"SOFTWARE\Classes\CLSID\{EngineConfig.Clsid}\InprocServer32");
        return server?.GetValue(null) is string dll && File.Exists(dll) ? dll : null;
    }

    public ApoStatus Detect()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        // Not installed yet: the outputs are still listed, so the app can offer to put the engine on the chosen one.
        if (RegisteredDll() is not { } dll) return new(false, null, null, Devices(hklm), IsEngine: true);
        return new(true, folder, FileVersionInfo.GetVersionInfo(dll).FileVersion ?? "1.0", Devices(hklm), IsEngine: true);
    }

    public bool CanWriteDirectly
    {
        get
        {
            if (!Directory.Exists(folder)) return false;
            var probe = Path.Combine(folder, $".lotussound-{Guid.NewGuid():N}.tmp");
            try { File.WriteAllText(probe, ""); File.Delete(probe); return true; }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { return false; }
        }
    }

    public string? ReadConfig() => Read("config.txt");
    public string? ReadOurs() => Read(ApoConfig.FileName);
    private string? Read(string name) => File.Exists(Path.Combine(folder, name)) ? File.ReadAllText(Path.Combine(folder, name)) : null;

    /// <summary>Extras (balance, mono, swap) for the next write; kept in the app's own text as comments the engine file is built from.</summary>
    public EngineExtras Extras { get; set; } = new();

    public Task<ApoWriteOutcome> WriteAsync(string ours, string config, bool mayElevate, CancellationToken cancellation)
    {
        try
        {
            if (!Directory.Exists(folder)) return Task.FromResult(ApoWriteOutcome.Failed); // made by the engine setup, with the right permissions
            ApoHost.AtomicWrite(Path.Combine(folder, ApoConfig.FileName), ours);
            ApoHost.AtomicWrite(Path.Combine(folder, "config.txt"), config);
            var target = EngineConfig.FileFor(EngineConfig.DeviceOf(ours));
            ApoHost.AtomicWrite(Path.Combine(folder, target), EngineConfig.FromApoText(ours, ApoConfig.HasInclude(config), Extras));
            // Each output keeps its own file (one EQ for the headphones, another for the speakers). "All outputs" (and power off)
            // replaces them all, so nothing older keeps applying somewhere.
            if (target == EngineConfig.DefaultFile)
                foreach (var old in SettingsFiles().Where(f => !Path.GetFileName(f).Equals(target, StringComparison.OrdinalIgnoreCase)))
                    File.Delete(old);
            return Task.FromResult(ApoWriteOutcome.Written);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            Log.Warning("Engine settings not written: {Message}", e.Message);
            return Task.FromResult(mayElevate ? ApoWriteOutcome.Failed : ApoWriteOutcome.Refused);
        }
    }

    /// <summary>The settings file the engine is using now for this output (what it really reads), or null.</summary>
    public string? ReadEngineFile(ApoDevice? device)
    {
        var own = device is null ? null : Path.Combine(folder, EngineConfig.FileFor(device.DeviceMatch));
        if (own is not null && File.Exists(own)) return File.ReadAllText(own);
        var all = Path.Combine(folder, EngineConfig.DefaultFile);
        return File.Exists(all) ? File.ReadAllText(all) : null;
    }

    public CheckResult Processing(ApoDevice? device)
    {
        if (device is null) return CheckResult.NotVerified("no-device");
        var path = Path.Combine(folder, $"status-{{{device.DeviceMatch.Trim('{', '}').ToUpperInvariant()}}}.txt");
        if (!File.Exists(path)) return CheckResult.NotVerified("no-sound-playing");
        try { return EngineConfig.Processing(EngineConfig.ParseStatus(File.ReadAllText(path)), DateTime.UtcNow); }
        catch (IOException) { return CheckResult.NotVerified("no-status"); }
    }

    private IEnumerable<string> SettingsFiles() =>
        Directory.EnumerateFiles(folder, "*.txt").Where(f =>
        {
            var name = Path.GetFileName(f);
            return name.Equals(EngineConfig.DefaultFile, StringComparison.OrdinalIgnoreCase) || (name.StartsWith('{') && name.EndsWith("}.txt", StringComparison.OrdinalIgnoreCase));
        });

    private static List<ApoDevice> Devices(RegistryKey hklm)
    {
        var result = new List<ApoDevice>();
        using var render = hklm.OpenSubKey(RenderKey);
        if (render is null) return result;
        foreach (var id in render.GetSubKeyNames())
        {
            using var key = render.OpenSubKey(id);
            if (key?.GetValue("DeviceState") is not int state || state != 1) continue;
            using var props = key.OpenSubKey("Properties");
            using var fx = key.OpenSubKey("FxProperties");
            var name = $"{props?.GetValue(DeviceDesc)} ({props?.GetValue(InterfaceName)})";
            var on = fx?.GetValue(EndpointEffects) is string[] list && list.Any(c => c.Equals(EngineConfig.Clsid, StringComparison.OrdinalIgnoreCase));
            var disabled = (props?.GetValue(DisableSysFx) ?? fx?.GetValue(DisableSysFx)) is int d && d == 1;
            result.Add(new ApoDevice("{0.0.0.00000000}." + id, name, on, !disabled, id.Trim('{', '}')));
        }
        return result;
    }
}

/// <summary>
/// The equalizer's backend, chosen on every call: the Lotus Sound engine when it is installed, or when Equalizer APO is not;
/// Equalizer APO when only it is installed (users who already had it keep working as before).
/// </summary>
public sealed class SwitchingApoHost(EngineHost engine, IApoHost apo, bool engineShipped) : IApoHost, IEngineExtras
{
    private IApoHost Current => EngineHost.RegisteredDll() is not null || (engineShipped && !apo.Detect().Installed) ? engine : apo;

    public ApoStatus Detect() => Current.Detect();
    public bool CanWriteDirectly => Current.CanWriteDirectly;
    public string? ReadConfig() => Current.ReadConfig();
    public string? ReadOurs() => Current.ReadOurs();
    public Task<ApoWriteOutcome> WriteAsync(string ours, string config, bool mayElevate, CancellationToken cancellation) => Current.WriteAsync(ours, config, mayElevate, cancellation);
    public CheckResult Processing(ApoDevice? device) => Current.Processing(device);
    public EngineExtras Extras { get => engine.Extras; set => engine.Extras = value; }
}
