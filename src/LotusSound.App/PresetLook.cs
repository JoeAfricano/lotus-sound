using LotusSound.Core.Eq;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace LotusSound.App;

/// <summary>x:Bind helpers for the preset gallery: an icon per built-in style and a small drawing of the curve.</summary>
public static class PresetLook
{
    public const double Width = 132, Height = 34;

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

    /// <summary>The preset's response, ±12 dB across the card; a flat line in the middle for Neutro.</summary>
    public static PointCollection Sparkline(IReadOnlyList<EqBand> bands)
    {
        var points = new PointCollection();
        var freqs = EqMath.Frequencies(48);
        var (lo, hi) = (Math.Log10(freqs[0]), Math.Log10(freqs[^1]));
        foreach (var f in freqs)
        {
            var db = Math.Clamp(EqMath.Response(bands.Where(b => b.Enabled), f), -12, 12);
            points.Add(new Point((Math.Log10(f) - lo) / (hi - lo) * Width, Height / 2 - db / 12 * (Height / 2 - 2)));
        }
        return points;
    }
}
