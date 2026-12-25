using LotusSound.Core.Eq;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace LotusSound.App;

/// <summary>
/// x:Bind helpers for the preset gallery: each built-in style has its own cover (a gradient in the rose family, never purple),
/// an icon and its real curve drawn across the cover.
/// </summary>
public static class PresetLook
{
    public const double Width = 184, Height = 72;

    public static string Glyph(string id) => id switch
    {
        "neutral" => "\uE9E9",
        "footsteps" => "\uE805",
        "footsteps_strong" => "\uE7FC",
        "cinema" => "\uE714",
        "voice" => "\uE8F2",
        "bass" => "\uE995",
        "night" => "\uE708",
        "openworld" => "\uE909",
        "racing" => "\uE804",
        "music" => "\uE8D6",
        "soft_treble" => "\uE7F6",
        "small_speakers" => "\uE7F5",
        _ => "\uE8EC", // imported or saved by the user
    };

    public static Brush Cover(string id)
    {
        var (a, b) = id switch
        {
            "footsteps" => (0xE8578F, 0x6E1A3E),
            "footsteps_strong" => (0xFF4D6D, 0x5C1228),
            "cinema" => (0xF28C6B, 0x5E2424),
            "voice" => (0xF2A7BE, 0x7A3550),
            "bass" => (0xC2185B, 0x350818),
            "night" => (0x6B2A45, 0x16101A),
            "openworld" => (0xF7B267, 0x7E3434),
            "racing" => (0xFF6B6B, 0x521616),
            "music" => (0xFF7EB3, 0x7E1A50),
            "soft_treble" => (0xFFC2D1, 0x7E4256),
            "small_speakers" => (0xE07A5F, 0x50201C),
            _ => (0x4A3540, 0x1E1B1F),
        };
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) };
        brush.GradientStops.Add(new GradientStop { Color = Rgb(a), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = Rgb(b), Offset = 1 });
        return brush;
    }

    private static Color Rgb(int rgb) => ColorHelper.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>The preset's response across the cover, ±12 dB around 60 % of its height (flat for Neutro).</summary>
    public static PointCollection Sparkline(IReadOnlyList<EqBand> bands)
    {
        var points = new PointCollection();
        foreach (var p in Curve(bands)) points.Add(p);
        return points;
    }

    /// <summary>The same curve closed down to the bottom edge, for a soft fill under it.</summary>
    public static PointCollection SparkArea(IReadOnlyList<EqBand> bands)
    {
        var points = new PointCollection { new Point(0, Height) };
        foreach (var p in Curve(bands)) points.Add(p);
        points.Add(new Point(Width, Height));
        return points;
    }

    private static IEnumerable<Point> Curve(IReadOnlyList<EqBand> bands)
    {
        var freqs = EqMath.Frequencies(60);
        var (lo, hi) = (Math.Log10(freqs[0]), Math.Log10(freqs[^1]));
        foreach (var f in freqs)
        {
            var db = Math.Clamp(EqMath.Response(bands.Where(b => b.Enabled), f), -12, 12);
            yield return new Point((Math.Log10(f) - lo) / (hi - lo) * Width, Height * 0.6 - db / 12 * (Height * 0.35));
        }
    }
}
