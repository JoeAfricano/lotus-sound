using LotusSound.Core.Domain;
using LotusSound.Core.Drivers;
using LotusSound.Infrastructure.Drivers;
using LotusSound.Infrastructure.Realtek;

namespace LotusSound.HardwareTests;

public class DriverReadTests
{
    // Read-only: motherboard, processor, Windows and drivers of this PC, then the guide built from them.
    [HardwareFact]
    public void Reads_the_PC_inventory_and_builds_the_guide()
    {
        var pc = new RegistryPcInventoryReader(new RealtekConsoleAutomation()).Read();
        Assert.NotNull(pc.BoardMaker);
        Assert.NotNull(pc.WindowsVersion);
        Assert.NotEmpty(pc.Video);
        Assert.NotEmpty(pc.Audio);
        var steps = DriverGuide.Build(pc);
        Assert.Equal(5, steps.Count);
        Console.WriteLine($"{pc.BoardMaker} {pc.BoardModel} | {pc.CpuMaker} | {pc.WindowsVersion} | console={pc.RealtekConsoleInstalled}");
        foreach (var s in steps) Console.WriteLine($"{s.Kind}: {s.Check.State} {s.Check.Reason} {s.Found?.Name} {s.Found?.Version}");
    }
}
