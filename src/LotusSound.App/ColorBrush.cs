using Microsoft.UI;
using Microsoft.UI.Xaml.Media;

namespace LotusSound.App;

/// <summary>x:Bind helper: "#RRGGBB" from the ViewModels to a brush (cached; a handful of jack colors).</summary>
public static class ColorBrush
{
    private static readonly Dictionary<string, SolidColorBrush> Cache = [];

    public static SolidColorBrush FromHex(string hex)
    {
        if (Cache.TryGetValue(hex, out var brush)) return brush;
        var rgb = hex.Length == 7 ? Convert.ToUInt32(hex[1..], 16) : 0x8C8389u;
        return Cache[hex] = new SolidColorBrush(ColorHelper.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }
}
