using LotusSound.Infrastructure.Eq;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>Real PC, read only: what the Equalizer APO detector sees (registry only; nothing is written).</summary>
public class ApoHardwareTests(ITestOutputHelper output)
{
    [HardwareFact]
    public void Detects_Equalizer_APO_from_the_registry_only()
    {
        var host = new ApoHost(Path.GetTempPath(), "none.exe", devInstance: true);
        var status = host.Detect();
        output.WriteLine($"APO installed={status.Installed} config={status.ConfigPath} version={status.Version} problem={status.Problem}");
        foreach (var d in status.Devices) output.WriteLine($"APO device {d.Name} registered={d.Registered} enhancements={d.EnhancementsOn}");
        Assert.Equal(Directory.Exists(@"C:\Program Files\EqualizerAPO"), status.Installed);
    }
}
