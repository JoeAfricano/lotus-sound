using LotusSound.Core.Health;

namespace LotusSound.Core.Eq;

/// <summary>
/// Game-like scenes to hear the equalizer with (Som › Equalizador › Testar com cenários). Made here, in memory, from
/// synthesis: no recording, no download, no licence to worry about. Each is an 8-second stereo loop, peaks kept under −6 dBFS,
/// played through the current output, so Equalizer APO processes it like any game.
/// </summary>
public static class TestScenes
{
    public enum Scene { Footsteps, Gunfight, Voices, Ambience, Music }

    private const int Rate = TestSounds.Rate;
    private const double Seconds = 8;

    public static float[] Build(Scene scene, int seed = 7)
    {
        var n = (int)(Rate * Seconds);
        var l = new float[n]; var r = new float[n];
        var rng = new Random(seed);
        switch (scene)
        {
            case Scene.Footsteps:
                // Steps walking from left to right and back, with a quiet room under them and one distant shot.
                for (var t = 0.2; t < Seconds - 0.3; t += 0.42)
                {
                    var pan = 0.5 + 0.45 * Math.Sin(t / Seconds * 2 * Math.PI);
                    Step(l, r, t, pan, rng);
                }
                Add(l, r, Noise(rng, 0.004, Seconds), 0, 0.5);
                Shot(l, r, 5.1, 0.85, rng, 0.25);
                break;
            case Scene.Gunfight:
                foreach (var (t, pan) in new[] { (0.3, 0.3), (0.42, 0.3), (0.54, 0.3), (1.6, 0.75), (1.75, 0.75), (4.6, 0.4), (4.7, 0.4), (4.8, 0.4), (6.5, 0.6) })
                    Shot(l, r, t, pan, rng, 0.8);
                Explosion(l, r, 2.6, rng);
                for (var t = 3.4; t < 4.4; t += 0.42) Step(l, r, t, 0.6, rng, 0.6);
                break;
            case Scene.Voices:
                // Two "teammates" talking (vowel-like synthesis, no words), one on each side, over a little game noise.
                Speak(l, r, 0.3, 2.6, 125, 0.35, rng);
                Speak(l, r, 3.2, 2.4, 210, 0.65, rng);
                Speak(l, r, 6.0, 1.6, 125, 0.35, rng);
                Add(l, r, Noise(rng, 0.01, Seconds), 0, 0.5);
                break;
            case Scene.Ambience:
                // Rain and wind with drops close by: lots of high detail and a low rumble.
                var rain = HighPass(Noise(rng, 0.05, Seconds), 1500);
                var wind = LowPass(Noise(rng, 0.12, Seconds), 300);
                Add(l, r, rain, 0, 0.45); Add(l, r, rain.Skip(Rate / 3).Concat(rain.Take(Rate / 3)).ToArray(), 0, 0.55);
                Add(l, r, wind, 0, 0.5);
                for (var i = 0; i < 40; i++) Drop(l, r, rng.NextDouble() * (Seconds - 0.1), rng.NextDouble(), rng);
                break;
            case Scene.Music:
                // 120 BPM: kick, hi-hat, bass line and a soft chord, enough to hear bass and treble presets.
                double[] bass = [55, 55, 73.4, 65.4];
                for (var beat = 0; beat < 16; beat++)
                {
                    var t = beat * 0.5;
                    Kick(l, r, t);
                    Hat(l, r, t + 0.25, rng);
                    Tone(l, r, t, 0.45, bass[beat / 4 % 4], 0.22, 0.5, sawish: true);
                }
                foreach (var (t, root) in new[] { (0.0, 220.0), (2.0, 220.0), (4.0, 293.7), (6.0, 261.6) })
                    foreach (var ratio in new[] { 1.0, 1.26, 1.5 }) Tone(l, r, t, 1.9, root * ratio, 0.05, 0.5);
                break;
        }
        return Interleave(l, r, 0.5f);
    }

    private static void Step(float[] l, float[] r, double t, double pan, Random rng, double level = 1)
    {
        Tone(l, r, t, 0.05, 90 + rng.Next(30), 0.35 * level, pan, decay: 0.012);
        var scuff = BandPass(Noise(rng, 0.25 * level, 0.07), 3200, 1.2);
        Fade(scuff, 0.002, 0.05);
        Add(l, r, scuff, t + 0.01, pan);
    }

    private static void Shot(float[] l, float[] r, double t, double pan, Random rng, double level)
    {
        var crack = Noise(rng, 0.9 * level, 0.25);
        Decay(crack, 0.04);
        Add(l, r, crack, t, pan);
        Tone(l, r, t, 0.2, 70, 0.6 * level, pan, decay: 0.05);
        var tail = LowPass(Noise(rng, 0.25 * level, 0.6), 900);
        Decay(tail, 0.2);
        Add(l, r, tail, t + 0.02, 1 - pan); // the room answers from the other side
    }

    private static void Explosion(float[] l, float[] r, double t, Random rng)
    {
        var rumble = LowPass(Noise(rng, 1.6, 1.8), 120);
        Decay(rumble, 0.55);
        Add(l, r, rumble, t, 0.5);
        var debris = BandPass(Noise(rng, 0.25, 1.2), 2500, 0.8);
        Decay(debris, 0.35);
        Add(l, r, debris, t + 0.05, 0.45);
    }

    private static void Speak(float[] l, float[] r, double start, double length, double pitch, double pan, Random rng)
    {
        double[][] vowels = [[730, 1090, 2440], [270, 2290, 3010], [570, 840, 2410], [300, 870, 2240], [530, 1840, 2480]];
        var count = (int)(length / 0.22);
        for (var s = 0; s < count; s++)
        {
            var t0 = start + s * 0.22;
            var len = (int)(0.2 * Rate);
            var pulse = new float[len];
            var f0 = pitch * (1 + 0.08 * Math.Sin(s * 1.3));
            for (var i = 0; i < len; i++) pulse[i] = (float)(((i * f0 / Rate) % 1.0) * 2 - 1) * 0.5f; // buzz like vocal folds
            var formants = vowels[rng.Next(vowels.Length)];
            var syllable = new float[len];
            foreach (var f in formants) { var band = BandPass(pulse, f, 6); for (var i = 0; i < len; i++) syllable[i] += band[i]; }
            Fade(syllable, 0.03, 0.06);
            Add(l, r, Scale(syllable, 0.9), t0, pan);
        }
    }

    private static void Drop(float[] l, float[] r, double t, double pan, Random rng)
    {
        var drop = HighPass(Noise(rng, 0.3, 0.02), 4000);
        Decay(drop, 0.004);
        Add(l, r, drop, t, pan);
    }

    private static void Kick(float[] l, float[] r, double t)
    {
        var len = (int)(0.3 * Rate); var k = new float[len]; double phase = 0;
        for (var i = 0; i < len; i++) { var f = 50 + 70 * Math.Exp(-i / (0.03 * Rate)); phase += 2 * Math.PI * f / Rate; k[i] = (float)(Math.Sin(phase) * Math.Exp(-i / (0.09 * Rate)) * 0.7); }
        Add(l, r, k, t, 0.5);
    }

    private static void Hat(float[] l, float[] r, double t, Random rng)
    {
        var h = HighPass(Noise(rng, 0.15, 0.05), 7000);
        Decay(h, 0.012);
        Add(l, r, h, t, 0.6);
    }

    private static void Tone(float[] l, float[] r, double t, double length, double freq, double level, double pan, double decay = 0, bool sawish = false)
    {
        var len = (int)(length * Rate); var x = new float[len];
        for (var i = 0; i < len; i++)
        {
            var ph = 2 * Math.PI * freq * i / Rate;
            var v = sawish ? Math.Sin(ph) + 0.3 * Math.Sin(2 * ph) + 0.15 * Math.Sin(3 * ph) : Math.Sin(ph);
            x[i] = (float)(v * level * (decay > 0 ? Math.Exp(-i / (decay * Rate)) : 1));
        }
        if (decay <= 0) Fade(x, 0.01, 0.05);
        Add(l, r, x, t, pan);
    }

    // ---- small DSP helpers ----
    private static float[] Noise(Random rng, double level, double seconds) =>
        Enumerable.Range(0, (int)(seconds * Rate)).Select(_ => (float)((rng.NextDouble() * 2 - 1) * level)).ToArray();

    private static float[] Scale(float[] x, double k) => x.Select(v => (float)(v * k)).ToArray();

    private static void Decay(float[] x, double tau) { for (var i = 0; i < x.Length; i++) x[i] *= (float)Math.Exp(-i / (tau * Rate)); }

    private static void Fade(float[] x, double fadeIn, double fadeOut)
    {
        int a = (int)(fadeIn * Rate), b = (int)(fadeOut * Rate);
        for (var i = 0; i < Math.Min(a, x.Length); i++) x[i] *= (float)i / a;
        for (var i = 0; i < Math.Min(b, x.Length); i++) x[x.Length - 1 - i] *= (float)i / b;
    }

    private static void Add(float[] l, float[] r, float[] x, double t, double pan)
    {
        var start = (int)(t * Rate);
        var (gl, gr) = ((float)Math.Cos(pan * Math.PI / 2), (float)Math.Sin(pan * Math.PI / 2)); // equal power
        for (var i = 0; i < x.Length && start + i < l.Length; i++) { l[start + i] += x[i] * gl; r[start + i] += x[i] * gr; }
    }

    private static float[] Interleave(float[] l, float[] r, float peak)
    {
        var max = Math.Max(l.Max(Math.Abs), r.Max(Math.Abs));
        var k = max > 0 ? peak / max : 1;
        var s = new float[l.Length * 2];
        for (var i = 0; i < l.Length; i++) { s[2 * i] = l[i] * k; s[2 * i + 1] = r[i] * k; }
        return s;
    }

    private static float[] LowPass(float[] x, double f) => Biquad(x, f, 0.707, 0);
    private static float[] HighPass(float[] x, double f) => Biquad(x, f, 0.707, 1);
    private static float[] BandPass(float[] x, double f, double q) => Biquad(x, f, q, 2);

    /// <summary>RBJ cookbook filters: 0 low-pass, 1 high-pass, 2 band-pass (constant peak).</summary>
    private static float[] Biquad(float[] x, double f, double q, int kind)
    {
        var w = 2 * Math.PI * Math.Min(f, Rate * 0.45) / Rate; var alpha = Math.Sin(w) / (2 * q); var c = Math.Cos(w);
        var (b0, b1, b2) = kind switch { 0 => ((1 - c) / 2, 1 - c, (1 - c) / 2), 1 => ((1 + c) / 2, -(1 + c), (1 + c) / 2), _ => (alpha, 0.0, -alpha) };
        var (a0, a1, a2) = (1 + alpha, -2 * c, 1 - alpha);
        var y = new float[x.Length]; double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (var i = 0; i < x.Length; i++)
        {
            var v = (b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0;
            (x2, x1, y2, y1) = (x1, x[i], y1, v);
            y[i] = (float)v;
        }
        return y;
    }
}
