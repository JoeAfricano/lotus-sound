using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Infrastructure.Audio;
using LotusSound.Infrastructure.Health;
using Xunit;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>
/// With the Lotus Sound engine installed on the default output (EngineSetup install), plays two tones and listens back:
/// the engine's settings file must really change what comes out. Opt-in: HARDWARE_ENGINE=&lt;endpoint {guid}&gt;.
/// Leaves no settings file behind (the engine then lets the sound pass untouched).
/// </summary>
[Collection("Speakers")] // these play and listen on the same output: one at a time
public class EngineHardwareTests(ITestOutputHelper output)
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LotusSound", "engine");

    private static float[] Tones()
    {
        var x = new float[TestSounds.Rate * 4 * 2];
        for (var i = 0; i < x.Length / 2; i++)
        {
            var t = (double)i / TestSounds.Rate;
            var v = (float)(0.15 * Math.Sin(2 * Math.PI * 100 * t) + 0.15 * Math.Sin(2 * Math.PI * 2000 * t));
            x[2 * i] = v; x[2 * i + 1] = v;
        }
        return x;
    }

    private static async Task<float[]> ListenAsync(byte[] wav)
    {
        var player = new WinmmSoundPlayer();
        var sum = new float[SpectrumAnalyzer.Bands]; var frames = 0;
        player.Loop(wav);
        try
        {
            await Task.Delay(600);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await new SpectrumCapture().RunAsync(l => { for (var i = 0; i < l.Length; i++) sum[i] += l[i]; frames++; }, stop.Token);
        }
        finally { player.Stop(); }
        return sum.Select(v => v / Math.Max(frames, 1)).ToArray();
    }

    private static double At(float[] s, double hz) =>
        s[Enumerable.Range(0, s.Length).OrderBy(b => Math.Abs(Math.Log(SpectrumAnalyzer.Centre(b) / hz))).First()];

    private static async Task SetAsync(string id, string? text)
    {
        var file = Path.Combine(Folder, id + ".txt");
        if (text is null) File.Delete(file); else File.WriteAllText(file, text);
        await Task.Delay(800);
    }

    [Fact]
    public async Task The_installed_engine_changes_what_comes_out()
    {
        var id = Environment.GetEnvironmentVariable("HARDWARE_ENGINE");
        if (string.IsNullOrEmpty(id)) return;
        var wav = TestSounds.Wav(Tones());
        try
        {
            await SetAsync(id, null);
            var plain = await ListenAsync(wav);
            await SetAsync(id, "band PK 2000 -18 2\n");
            var cut = await ListenAsync(wav);
            await SetAsync(id, "gain -60 -60\n");
            var quiet = await ListenAsync(wav);
            output.WriteLine($"untouched: 100 Hz={At(plain, 100):0.000} 2 kHz={At(plain, 2000):0.000}");
            output.WriteLine($"-18 dB at 2 kHz: 100 Hz={At(cut, 100):0.000} 2 kHz={At(cut, 2000):0.000}");
            output.WriteLine($"-60 dB both sides: 100 Hz={At(quiet, 100):0.000} 2 kHz={At(quiet, 2000):0.000} max={quiet.Max():0.000}");
            Assert.True(plain.Max() > 0.05, "the tones were not heard back");
            Assert.True(At(cut, 2000) < At(plain, 2000) - 0.05, "the 2 kHz cut did not show");
            Assert.True(Math.Abs(At(cut, 100) - At(plain, 100)) < 0.05, "100 Hz should stay");
            Assert.True(quiet.Max() < plain.Max() / 2, "-60 dB did not quiet the sound");
            var status = File.ReadAllText(Path.Combine(Folder, $"status-{id}.txt"));
            output.WriteLine(status);
            Assert.Contains("settings 1", status);
        }
        finally { await SetAsync(id, null); }
    }
}
