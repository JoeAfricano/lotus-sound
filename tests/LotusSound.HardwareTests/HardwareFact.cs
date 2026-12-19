namespace LotusSound.HardwareTests;

public sealed class HardwareFactAttribute : FactAttribute
{
    public HardwareFactAttribute() { if (Environment.GetEnvironmentVariable("HARDWARE") != "1") Skip = "Hardware tests run only with HARDWARE=1."; }
}

public class HardwareSmokeTests
{
    // M1 adds the real read-only enumeration checks here.
    [HardwareFact]
    public void Data_folder_can_be_resolved_on_this_PC() =>
        Assert.True(Directory.Exists(LotusSound.Infrastructure.AppPaths.Resolve(devInstance: true).Root));
}
