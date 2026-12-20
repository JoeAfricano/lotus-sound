using LotusSound.Core.Mixer;
using LotusSound.Infrastructure.Audio;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>Real PC, read only: lists the programs playing on the default output, with their group, volume and peak.</summary>
public class MixerHardwareTests(ITestOutputHelper output)
{
    [HardwareFact]
    public async Task Reads_the_programs_on_the_default_output()
    {
        var backend = new CoreAudioSessions();
        var sessions = await backend.ReadAsync(CancellationToken.None);
        var peaks = await backend.PeaksAsync(CancellationToken.None);
        foreach (var s in sessions)
            output.WriteLine($"SESSION {s.DisplayName} [{s.ProcessName}] group={SessionGrouper.Classify(s, _ => null)} vol={s.Volume:0.00} mute={s.Muted} peak={peaks.GetValueOrDefault(s.Key):0.00}");
        Assert.NotEmpty(sessions); // Windows always has the system sounds session
    }
}
