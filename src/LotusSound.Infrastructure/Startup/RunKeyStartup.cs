using LotusSound.Core.Abstractions;
using Microsoft.Win32;
using Serilog;

namespace LotusSound.Infrastructure.Startup;

/// <summary>
/// Iniciar com o Windows through the current user's Run key (HKCU, no administrator). The value starts this exe with --tray,
/// so it opens hidden. Every change is read back.
/// </summary>
public sealed class RunKeyStartup(string exePath) : IStartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "LotusSound";
    private string Command => $"\"{exePath}\" --tray";

    public bool IsEnabled
    {
        get
        {
            try { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue(Name) as string == Command; }
            catch (Exception ex) { Log.Warning(ex, "Reading the start-with-Windows entry failed"); return false; }
        }
    }

    public bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled) key.SetValue(Name, Command, RegistryValueKind.String);
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
        catch (Exception ex) { Log.Warning(ex, "Changing the start-with-Windows entry failed"); }
        var ok = IsEnabled == enabled;
        Log.Information("Start with Windows -> {Enabled} (read back {Ok})", enabled, ok);
        return ok;
    }
}

/// <summary>Development instance and screen tests: never touches the real Run key.</summary>
public sealed class MemoryStartup : IStartupRegistration
{
    public bool IsEnabled { get; private set; }
    public bool SetEnabled(bool enabled) { IsEnabled = enabled; return true; }
}
