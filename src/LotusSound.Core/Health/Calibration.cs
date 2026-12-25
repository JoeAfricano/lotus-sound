using LotusSound.Core.Eq;

namespace LotusSound.Core.Health;

public enum Side { Left, Right, Center }

public enum ChannelVerdict { Correct, Swapped, MaybeMono, Unsure }

/// <summary>"De onde veio o som?": three sounds (left, right, centre) in random order; the answers say if the channels are swapped or mono.</summary>
public sealed class ChannelTest(Random random)
{
    public IReadOnlyList<Side> Rounds { get; } = new[] { Side.Left, Side.Right, Side.Center }.OrderBy(_ => random.Next()).ToList();
    public List<Side> Answers { get; } = [];
    public bool Finished => Answers.Count == Rounds.Count;
    public Side? Current => Finished ? null : Rounds[Answers.Count];

    public void Answer(Side side) { if (!Finished) Answers.Add(side); }

    public ChannelVerdict Verdict()
    {
        var map = Rounds.Zip(Answers).ToDictionary(p => p.First, p => p.Second);
        if (!Finished) return ChannelVerdict.Unsure;
        if (map.All(p => p.Key == p.Value)) return ChannelVerdict.Correct;
        if (map[Side.Left] == Side.Right && map[Side.Right] == Side.Left) return ChannelVerdict.Swapped;
        if (map[Side.Left] == Side.Center && map[Side.Right] == Side.Center) return ChannelVerdict.MaybeMono;
        return ChannelVerdict.Unsure;
    }
}

/// <summary>Blind ABX test: 8 rounds, X is A or B at random; the result says how likely the score was luck (binomial).</summary>
public sealed class AbxTest(Random random, int rounds = 8)
{
    public IReadOnlyList<bool> XIsA { get; } = Enumerable.Range(0, rounds).Select(_ => random.Next(2) == 0).ToList();
    public List<bool> Answers { get; } = [];
    public int Round => Answers.Count;
    public bool Finished => Answers.Count == XIsA.Count;
    public int Correct => XIsA.Zip(Answers).Count(p => p.First == p.Second);

    public void Answer(bool saysA) { if (!Finished) Answers.Add(saysA); }

    /// <summary>Probability of getting at least k right out of n by guessing.</summary>
    public static double Luck(int k, int n)
    {
        double sum = 0;
        for (var i = k; i <= n; i++) sum += Choose(n, i);
        return sum / Math.Pow(2, n);
    }

    private static double Choose(int n, int k)
    {
        double r = 1;
        for (var i = 1; i <= k; i++) r = r * (n - k + i) / i;
        return r;
    }
}

/// <summary>Small sounds for the games, made in memory (nothing downloaded) and played on the current output.</summary>
public static class TestSounds
{
    public const int Rate = 48000;

    /// <summary>Stereo tone burst with a soft start and end; pan left/right/centre. Quiet on purpose.</summary>
    public static float[] Tone(Side side, double seconds = 0.8, double frequency = 660, float level = 0.2f)
    {
        var n = (int)(seconds * Rate);
        var data = new float[n * 2];
        for (var i = 0; i < n; i++)
        {
            var fade = Math.Min(1, Math.Min(i, n - i) / (0.03 * Rate));
            var v = (float)(Math.Sin(2 * Math.PI * frequency * i / Rate) * fade) * level;
            data[2 * i] = side == Side.Right ? 0 : v;
            data[2 * i + 1] = side == Side.Left ? 0 : v;
        }
        return data;
    }

    /// <summary>Pink noise (Paul Kellet's filter), mono duplicated to stereo.</summary>
    public static float[] PinkNoise(double seconds, int seed, float level = 0.12f)
    {
        var random = new Random(seed);
        var n = (int)(seconds * Rate);
        var data = new float[n * 2];
        double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
        for (var i = 0; i < n; i++)
        {
            var w = random.NextDouble() * 2 - 1;
            b0 = 0.99886 * b0 + w * 0.0555179; b1 = 0.99332 * b1 + w * 0.0750759; b2 = 0.96900 * b2 + w * 0.1538520;
            b3 = 0.86650 * b3 + w * 0.3104856; b4 = 0.55000 * b4 + w * 0.5329522; b5 = -0.7616 * b5 - w * 0.0168980;
            var pink = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362) * 0.11;
            b6 = w * 0.115926;
            var fade = Math.Min(1, Math.Min(i, n - i) / (0.03 * Rate));
            data[2 * i] = data[2 * i + 1] = (float)(pink * fade) * level;
        }
        return data;
    }

    /// <summary>The preset applied in software (the same RBJ filters), then matched to the original level so louder never wins.</summary>
    public static float[] WithEq(float[] stereo, IReadOnlyList<EqBand> bands)
    {
        var output = (float[])stereo.Clone();
        foreach (var band in bands.Where(b => b.Enabled).Select(b => b.Clamped()))
        {
            var (b0, b1, b2, a0, a1, a2) = EqMath.Coefficients(band);
            for (var ch = 0; ch < 2; ch++)
            {
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                for (var i = ch; i < output.Length; i += 2)
                {
                    double x = output[i];
                    var y = (b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0;
                    x2 = x1; x1 = x; y2 = y1; y1 = y;
                    output[i] = (float)y;
                }
            }
        }
        var gain = Rms(stereo) / Math.Max(Rms(output), 1e-9);
        var peak = output.Max(Math.Abs) * gain;
        if (peak > 0.95) gain *= 0.95 / peak; // never clip
        for (var i = 0; i < output.Length; i++) output[i] = (float)(output[i] * gain);
        return output;
    }

    public static double Rms(float[] data) => Math.Sqrt(data.Average(v => (double)v * v));

    /// <summary>16-bit PCM stereo WAV in memory.</summary>
    public static byte[] Wav(float[] stereo)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var bytes = stereo.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var v in stereo) w.Write((short)Math.Clamp(v * 32767f, -32768f, 32767f));
        w.Flush();
        return ms.ToArray();
    }
}

/// <summary>Plays a WAV from memory on the current output (the games only; nothing plays without the user pressing a button).</summary>
public interface ISoundPlayer
{
    void Play(byte[] wav);
    /// <summary>Plays over and over until <see cref="Stop"/> (equalizer scenes).</summary>
    void Loop(byte[] wav) => Play(wav);
    void Stop() { }
}
