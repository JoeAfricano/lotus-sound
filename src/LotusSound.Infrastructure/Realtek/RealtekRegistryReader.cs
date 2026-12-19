using Microsoft.Win32;
using LotusSound.Core.Realtek;

namespace LotusSound.Infrastructure.Realtek;

/// <summary>Read-only: which Realtek device and driver version is behind an output (keys readable without admin).</summary>
public sealed class RealtekRegistryReader : IRealtekDeviceReader
{
    public RealtekDevice? Find(string? adapterDeviceId)
    {
        var instance = AdapterIds.ToInstanceId(adapterDeviceId);
        if (instance is null || !instance.Contains("VEN_10EC", StringComparison.OrdinalIgnoreCase)) return null;
        using var e = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\{instance}");
        if (e?.GetValue("Driver") is not string driverKey) return null;
        using var cls = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\Class\{driverKey}");
        return cls?.GetValue("DriverVersion") is string version ? new RealtekDevice(instance, version) : null;
    }
}
