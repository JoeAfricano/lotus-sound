using LotusSound.Infrastructure.Audio;
using Xunit;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>Reading only: loopback of the default playback device for one second; nothing changes in Windows.</summary>
[Collection("Speakers")] // these play and listen on the same output: one at a time
public class SpectrumHardwareTests(ITestOutputHelper output)
{
    [HardwareFact]
    public async Task Loopback_of_the_default_output_delivers_frames()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var frames = 0; float loudest = 0;
        var ok = await new SpectrumCapture().RunAsync(levels => { frames++; loudest = Math.Max(loudest, levels.Max()); }, stop.Token);
        output.WriteLine($"ok={ok} frames={frames} loudest={loudest:0.00}");
        Assert.True(ok);
        Assert.InRange(frames, 15, 40); // ~30 a second
    }
}
