using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Infrastructure.Audio;
using LotusSound.Infrastructure.Health;
using Xunit;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>Plays the equalizer test scenes out loud (moderate level) and listens back by loopback. Opt-in: HARDWARE_SOUND=1.</summary>
[Collection("Speakers")] // these play and listen on the same output: one at a time
public class SceneHardwareTests(ITestOutputHelper output)
{
    private static async Task<float[]> ListenAsync(byte[] wav, double seconds)
    {
        var player = new WinmmSoundPlayer();
        var sum = new float[SpectrumAnalyzer.Bands]; var frames = 0;
        player.Loop(wav);
        try
        {
            await Task.Delay(400);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            await new SpectrumCapture().RunAsync(l => { for (var i = 0; i < l.Length; i++) sum[i] += l[i]; frames++; }, stop.Token);
        }
        finally { player.Stop(); }
        return sum.Select(v => v / Math.Max(frames, 1)).ToArray();
    }

    private static double Range(float[] s, double lo, double hi) =>
        Enumerable.Range(0, s.Length).Where(b => SpectrumAnalyzer.Centre(b) >= lo && SpectrumAnalyzer.Centre(b) < hi).Average(b => s[b]);

    [Fact]
    public async Task Every_scene_really_plays_and_a_preset_changes_what_comes_out()
    {
        if (Environment.GetEnvironmentVariable("HARDWARE_SOUND") != "1") return;
        foreach (var scene in Enum.GetValues<TestScenes.Scene>())
        {
            var s = await ListenAsync(TestSounds.Wav(TestScenes.Build(scene)), 2);
            output.WriteLine($"{scene}: low={Range(s, 20, 250):0.000} mid={Range(s, 250, 4000):0.000} high={Range(s, 4000, 20000):0.000}");
            Assert.True(s.Max() > 0.05, $"{scene} was not heard back");
        }
        var silence = await ListenAsync(TestSounds.Wav(new float[TestSounds.Rate * 2]), 2);
        output.WriteLine($"nothing of ours playing: low={Range(silence, 20, 250):0.000} mid={Range(silence, 250, 4000):0.000} high={Range(silence, 4000, 20000):0.000}");
        Assert.True(silence.Max() < 0.05, "something else is playing; the check would not be fair");
        var presets = EqPresets.BuiltIn(k => k);
        foreach (var id in new[] { "voice", "bass" })
        {
            var a = new SpectrumAnalyzer(TestSounds.Rate); var sum = new float[SpectrumAnalyzer.Bands]; var n = 0;
            var x = TestSounds.WithEq(TestScenes.Build(TestScenes.Scene.Music), presets.First(p => p.Id == id).Bands);
            for (var i = 0; i + 3200 <= x.Length / 2; i += 1600) { a.Push(Enumerable.Range(i, 1600).Select(k => (x[2 * k] + x[2 * k + 1]) / 2).ToArray()); var l = a.Compute(); for (var b = 0; b < l.Length; b++) sum[b] += l[b]; n++; }
            var s = sum.Select(v => v / n).ToArray();
            output.WriteLine($"offline {id}: tilt={Range(s, 20, 150) - Range(s, 800, 4000):0.000}");
        }
        var music = TestScenes.Build(TestScenes.Scene.Music);
        var flat = await ListenAsync(TestSounds.Wav(TestSounds.WithEq(music, presets.First(p => p.Id == "voice").Bands)), 2);
        var bass = await ListenAsync(TestSounds.Wav(TestSounds.WithEq(music, presets.First(p => p.Id == "bass").Bands)), 2);
        var tiltFlat = Range(flat, 20, 150) - Range(flat, 800, 4000);
        var tiltBass = Range(bass, 20, 150) - Range(bass, 800, 4000);
        output.WriteLine($"music tilt (low minus high): voice preset={tiltFlat:0.000} bass preset={tiltBass:0.000}");
        Assert.True(tiltBass > tiltFlat, "the bass preset did not tilt the sound towards bass");
    }
}
