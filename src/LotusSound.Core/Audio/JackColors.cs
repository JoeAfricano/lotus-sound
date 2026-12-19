namespace LotusSound.Core.Audio;

/// <summary>Names the color a driver reports with the nearest standard jack color (HD Audio uses a small palette).</summary>
public static class JackColors
{
    private static readonly (uint Rgb, string Key)[] Palette =
    [
        (0x00FF00, "Color_Green"), (0x0000FF, "Color_Blue"), (0xFF00FF, "Color_Pink"), (0xFFC0CB, "Color_Pink"),
        (0xFFA500, "Color_Orange"), (0x000001, "Color_Black"), (0x808080, "Color_Gray"), (0xFFFFFF, "Color_White"),
        (0xFFFF00, "Color_Yellow"), (0xFF0000, "Color_Red"), (0x804000, "Color_Brown"),
    ];

    public static string TextKey(string hex, bool hasColor)
    {
        if (!hasColor || hex.Length != 7) return "Color_Unknown";
        var rgb = Convert.ToUInt32(hex[1..], 16);
        return Palette.MinBy(p => Distance(p.Rgb, rgb)).Key;
    }

    private static int Distance(uint a, uint b)
    {
        int dr = (int)((a >> 16) & 0xFF) - (int)((b >> 16) & 0xFF), dg = (int)((a >> 8) & 0xFF) - (int)((b >> 8) & 0xFF), db = (int)(a & 0xFF) - (int)(b & 0xFF);
        return dr * dr + dg * dg + db * db;
    }
}
