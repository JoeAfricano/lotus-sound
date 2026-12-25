using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Core.Journal;
using LotusSound.Infrastructure.Audio;
using LotusSound.Infrastructure.Eq;
using LotusSound.Infrastructure.Health;
using Xunit;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>
/// The app's own path on the real PC: EqualizerService → EngineHost → the installed engine, listened back by loopback.
/// Apply, A/B, power off (remove) and undo must each be heard. Opt-in: HARDWARE_ENGINE=&lt;endpoint {guid}&gt;. Ends with the engine
/// letting the sound pass untouched (the app's files are put back as they were).
/// </summary>
[Collection("Speakers")] // these play and listen on the same output: one at a time
public class EngineEqualizerHardwareTests(ITestOutputHelper output)
{
    private sealed class Store : IOperationStore
    {
        private readonly List<OperationRecord> items = [];
        public void Insert(OperationRecord record) => items.Add(record);
        public void Update(OperationRecord record) => items[items.FindIndex(r => r.Id == record.Id)] = record;
        public OperationRecord? Get(Guid id) => items.FirstOrDefault(r => r.Id == id);
        public IReadOnlyList<OperationRecord> List(int limit = 200) => items.Take(limit).ToList();
    }

    private sealed class Quiet : IAppLog { public void Info(string m) { } public void Warning(string m, Exception? e = null) { } }

    private static float[] Tones()
    {
        var x = new float[TestSounds.Rate * 4 * 2];
        for (var i = 0; i < x.Length / 2; i++)
        {
            var t = (double)i / TestSounds.Rate;
            x[2 * i] = x[2 * i + 1] = (float)(0.15 * Math.Sin(2 * Math.PI * 100 * t) + 0.15 * Math.Sin(2 * Math.PI * 2000 * t));
        }
        return x;
    }

    private static async Task<float[]> ListenAsync(byte[] wav, Func<CheckResult>? whilePlaying = null, Action<CheckResult>? seen = null)
    {
        var player = new WinmmSoundPlayer();
        var sum = new float[SpectrumAnalyzer.Bands]; var frames = 0;
        player.Loop(wav);
        try
        {
            await Task.Delay(700);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await new SpectrumCapture().RunAsync(l => { for (var i = 0; i < l.Length; i++) sum[i] += l[i]; frames++; }, stop.Token);
            if (whilePlaying is not null) { await Task.Delay(2200); seen?.Invoke(whilePlaying()); }
        }
        finally { player.Stop(); }
        return sum.Select(v => v / Math.Max(frames, 1)).ToArray();
    }

    private static double At(float[] s, double hz) =>
        s[Enumerable.Range(0, s.Length).OrderBy(b => Math.Abs(Math.Log(SpectrumAnalyzer.Centre(b) / hz))).First()];

    [Fact]
    public async Task Apply_compare_off_and_undo_are_heard_through_the_app_path()
    {
        var id = Environment.GetEnvironmentVariable("HARDWARE_ENGINE");
        if (string.IsNullOrEmpty(id)) return;
        var folder = EngineHost.DefaultFolder;
        var keep = new[] { "config.txt", ApoConfig.FileName, EngineConfig.FileFor(id), EngineConfig.DefaultFile }
            .ToDictionary(f => f, f => File.Exists(Path.Combine(folder, f)) ? File.ReadAllText(Path.Combine(folder, f)) : null);
        var host = new EngineHost(folder);
        var service = new EqualizerService(host, new OperationJournal(new Store(), TimeProvider.System), new Quiet(), Path.Combine(Path.GetTempPath(), "ls-eng-" + Guid.NewGuid()));
        var status = host.Detect();
        var device = status.Devices.Single(d => d.DeviceMatch.Equals(id.Trim('{', '}'), StringComparison.OrdinalIgnoreCase));
        Assert.True(status.Installed && status.IsEngine && device.Registered, "the engine is not installed on this output");
        var cut = new EqPreset("t", "Corte 2 kHz", "", [new EqBand(FilterKind.Peaking, 2000, -18, 2)], 0);
        var wav = TestSounds.Wav(Tones());
        try
        {
            await host.WriteAsync(ApoConfig.Build(cut, device.DeviceMatch), "", false, default); // power off first
            var plain = await ListenAsync(wav);
            Assert.Equal(EqApplyOutcome.Applied, await service.ApplyAsync(cut, device, default, mayElevate: false));
            CheckResult processing = CheckResult.NotVerified("x");
            var applied = await ListenAsync(wav, () => service.Checks(device).Single(c => c.Key == "processing").Result, r => processing = r);
            Assert.True(await service.CompareAsync(cut, device, withEq: false, default));
            var compared = await ListenAsync(wav);
            Assert.True(await service.CompareAsync(cut, device, withEq: true, default));
            var back = await ListenAsync(wav);
            var removed = await service.RemoveAsync(default);
            var off = await ListenAsync(wav);
            output.WriteLine($"plain   2k={At(plain, 2000):0.000} 100={At(plain, 100):0.000}");
            output.WriteLine($"applied 2k={At(applied, 2000):0.000} 100={At(applied, 100):0.000}  processing={processing.State} {processing.Reason}");
            output.WriteLine($"A/B off 2k={At(compared, 2000):0.000} 100={At(compared, 100):0.000}");
            output.WriteLine($"A/B on  2k={At(back, 2000):0.000}");
            output.WriteLine($"power off ({removed.State}) 2k={At(off, 2000):0.000}");
            Assert.True(At(applied, 2000) < At(plain, 2000) - 0.05, "apply was not heard");
            Assert.Equal(CheckState.Ok, processing.State);
            Assert.True(At(compared, 2000) > At(applied, 2000) + 0.05, "A/B without EQ was not heard");
            Assert.True(Math.Abs(At(back, 2000) - At(applied, 2000)) < 0.03, "A/B back to EQ differs");
            Assert.Equal(CheckState.Ok, removed.State);
            Assert.True(Math.Abs(At(off, 2000) - At(plain, 2000)) < 0.03, "power off did not bring the sound back");
        }
        finally
        {
            foreach (var (file, text) in keep)
            {
                var path = Path.Combine(folder, file);
                if (text is null) File.Delete(path); else File.WriteAllText(path, text);
            }
        }
    }
}
