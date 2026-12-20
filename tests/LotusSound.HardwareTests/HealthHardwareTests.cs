using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Infrastructure.Audio;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>Real PC, read only: the health checks on what this PC reports (sample rates, Bluetooth, outputs).</summary>
public class HealthHardwareTests(ITestOutputHelper output)
{
    [HardwareFact]
    public async Task Health_checks_run_on_the_real_readings()
    {
        var raw = await new CoreAudioReader().ReadAsync(CancellationToken.None);
        foreach (var e in raw.Endpoints.Where(e => e.State == 1)) output.WriteLine($"OUTPUT {e.Name} rate={e.SampleRate}");
        var checks = HealthChecks.Run(new HealthInputs(raw, null, false, ApoStatus.Missing, null, [], false, DateTimeOffset.Now));
        foreach (var c in checks) output.WriteLine($"CHECK {c.Key} {c.Result.State} {c.Result.Reason} {c.Evidence}");
        Assert.Contains(raw.Endpoints, e => e.State == 1 && e.SampleRate is > 0);
    }
}
