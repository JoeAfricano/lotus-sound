namespace LotusSound.Core.Eq;

/// <summary>
/// Live spectrum of what is playing (drawn behind the equalizer curve). Only runs while the Equalizer is on screen; the audio is
/// analysed in memory and never stored or sent anywhere.
/// </summary>
public interface ISpectrumSource
{
    /// <summary>Calls <paramref name="frame"/> about 30 times a second with <see cref="SpectrumAnalyzer.Bands"/> levels (0..1) until cancelled.
    /// Returns false when the playback device cannot be read (then the view shows no spectrum).</summary>
    Task<bool> RunAsync(Action<float[]> frame, CancellationToken cancellation);
}

/// <summary>Mono samples in, smoothed log-spaced band levels out (0 = −60 dBFS or less, 1 = 0 dBFS). Pure math, no I/O.</summary>
public sealed class SpectrumAnalyzer
{
    public const int Size = 2048, Bands = 48;
    public const double Low = 20, High = 20000, Floor = -60;

    private readonly float[] ring = new float[Size];
    private readonly double[] window = new double[Size];
    private readonly float[] levels = new float[Bands];
    private readonly int[] edges = new int[Bands + 1];
    private int write;

    public SpectrumAnalyzer(int sampleRate)
    {
        for (var i = 0; i < Size; i++) window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Size - 1)); // Hann
        var binHz = (double)sampleRate / Size;
        for (var b = 0; b <= Bands; b++)
        {
            var f = Low * Math.Pow(High / Low, (double)b / Bands);
            edges[b] = Math.Clamp((int)Math.Round(f / binHz), 1, Size / 2 - 1);
        }
    }

    /// <summary>Centre frequency of band <paramref name="band"/> (for placing the bar on the log axis).</summary>
    public static double Centre(int band) => Low * Math.Pow(High / Low, (band + 0.5) / Bands);

    public void Push(ReadOnlySpan<float> mono)
    {
        foreach (var s in mono) { ring[write] = s; write = (write + 1) % Size; }
    }

    /// <summary>FFT of the last <see cref="Size"/> samples; bars rise at once and fall slowly, like a meter.</summary>
    public float[] Compute()
    {
        var re = new double[Size]; var im = new double[Size];
        for (var i = 0; i < Size; i++) re[i] = ring[(write + i) % Size] * window[i];
        Fft(re, im);
        for (var b = 0; b < Bands; b++)
        {
            double peak = 0;
            for (var k = edges[b]; k <= Math.Max(edges[b], edges[b + 1] - 1); k++) peak = Math.Max(peak, re[k] * re[k] + im[k] * im[k]);
            var db = 10 * Math.Log10(peak * 4 / (Size * Size * 0.25) + 1e-12); // Hann gain 0.5, one-sided spectrum
            var target = (float)Math.Clamp((db - Floor) / -Floor, 0, 1);
            levels[b] = target >= levels[b] ? target : Math.Max(target, levels[b] - 0.04f);
        }
        return (float[])levels.Clone();
    }

    private static void Fft(double[] re, double[] im)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (var len = 2; len <= n; len <<= 1)
        {
            var angle = -2 * Math.PI / len;
            for (var i = 0; i < n; i += len)
                for (var k = 0; k < len / 2; k++)
                {
                    var (wr, wi) = (Math.Cos(angle * k), Math.Sin(angle * k));
                    var (ur, ui) = (re[i + k], im[i + k]);
                    var (vr, vi) = (re[i + k + len / 2] * wr - im[i + k + len / 2] * wi, re[i + k + len / 2] * wi + im[i + k + len / 2] * wr);
                    (re[i + k], im[i + k]) = (ur + vr, ui + vi);
                    (re[i + k + len / 2], im[i + k + len / 2]) = (ur - vr, ui - vi);
                }
        }
    }
}
