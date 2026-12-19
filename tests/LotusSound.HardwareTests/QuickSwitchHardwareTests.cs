using LotusSound.Core.Audio;
using LotusSound.Infrastructure.Audio;

namespace LotusSound.HardwareTests;

public class QuickSwitchHardwareTests
{
    // Calls IPolicyConfig.SetDefaultEndpoint with the device that is ALREADY the default: proves the interface and the
    // vtable slot on this Windows build without changing anything the user hears.
    [HardwareFact]
    public async Task Policy_config_accepts_the_current_default_and_nothing_changes()
    {
        var setter = new PolicyConfigDefaultSetter();
        Assert.True(setter.IsAvailable);
        var before = await new CoreAudioReader().ReadAsync(CancellationToken.None);
        Assert.NotNull(before.DefaultId);
        Assert.True(await setter.SetDefaultAsync(before.DefaultId!, CancellationToken.None));
        var after = await new CoreAudioReader().ReadAsync(CancellationToken.None);
        Assert.Equal(before.DefaultId, after.DefaultId);
        Console.WriteLine($"Default kept: {before.Endpoints.First(e => e.Id == before.DefaultId).Name}; active outputs: {before.Endpoints.Count(e => e.State == 1)}");
    }
}
