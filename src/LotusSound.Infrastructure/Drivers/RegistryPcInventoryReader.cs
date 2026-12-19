using LotusSound.Core.Drivers;
using LotusSound.Core.Realtek;
using Microsoft.Win32;

namespace LotusSound.Infrastructure.Drivers;

/// <summary>
/// Reads the motherboard, processor, Windows version and the installed display and sound drivers from the registry.
/// Every key used here is readable without administrator. Nothing is written.
/// </summary>
public sealed class RegistryPcInventoryReader(IRealtekConsole console) : IPcInventoryReader
{
    private const string DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string MediaClass = "{4d36e96c-e325-11ce-bfc1-08002be10318}";

    public PcInventory Read()
    {
        using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        using var cpu = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return new PcInventory(
            Text(bios, "BaseBoardManufacturer"), Text(bios, "BaseBoardProduct"), Text(bios, "BIOSVersion"),
            Text(cpu, "VendorIdentifier"), WindowsVersion(),
            Drivers(DisplayClass), Drivers(MediaClass), console.IsInstalled);
    }

    private static string? WindowsVersion()
    {
        using var nt = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        if (Text(nt, "CurrentBuild") is not { } build || !int.TryParse(build, out var number)) return null;
        // ProductName still says "Windows 10" on Windows 11: the build number is what tells them apart.
        var name = number >= 22000 ? "Windows 11" : "Windows 10";
        return Text(nt, "DisplayVersion") is { } display ? $"{name} {display} (build {build})" : $"{name} (build {build})";
    }

    private static List<DriverEntry> Drivers(string classGuid)
    {
        using var cls = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\Class\{classGuid}");
        if (cls is null) return [];
        var list = new List<DriverEntry>();
        foreach (var name in cls.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsAsciiDigit)).Order())
        {
            try
            {
                using var key = cls.OpenSubKey(name);
                if (Text(key, "DriverDesc") is not { } desc) continue;
                list.Add(new DriverEntry(desc, Text(key, "ProviderName") ?? "", Text(key, "DriverVersion") ?? "", Text(key, "DriverDate"),
                    Text(key, "MatchingDeviceId") ?? ""));
            }
            catch (System.Security.SecurityException) { /* a key we may not read is simply left out */ }
        }
        return list;
    }

    private static string? Text(RegistryKey? key, string value) => key?.GetValue(value) is string s && s.Trim().Length > 0 ? s.Trim() : null;
}
