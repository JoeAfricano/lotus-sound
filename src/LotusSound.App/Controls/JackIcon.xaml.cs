using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace LotusSound.App.Controls;

/// <summary>A realistic jack in the color the driver reports. Plugged = halo + rose ring; Unknown = "?" badge.</summary>
public sealed partial class JackIcon : UserControl
{
    public static readonly DependencyProperty ColorHexProperty = DependencyProperty.Register(nameof(ColorHex), typeof(string), typeof(JackIcon), new PropertyMetadata("#8C8389", Changed));
    public static readonly DependencyProperty IsPluggedProperty = DependencyProperty.Register(nameof(IsPlugged), typeof(bool), typeof(JackIcon), new PropertyMetadata(false, Changed));
    public static readonly DependencyProperty IsUnknownProperty = DependencyProperty.Register(nameof(IsUnknown), typeof(bool), typeof(JackIcon), new PropertyMetadata(false, Changed));

    public JackIcon()
    {
        InitializeComponent();
        Apply();
    }

    public string ColorHex { get => (string)GetValue(ColorHexProperty); set => SetValue(ColorHexProperty, value); }
    public bool IsPlugged { get => (bool)GetValue(IsPluggedProperty); set => SetValue(IsPluggedProperty, value); }
    public bool IsUnknown { get => (bool)GetValue(IsUnknownProperty); set => SetValue(IsUnknownProperty, value); }

    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((JackIcon)d).Apply();

    private void Apply()
    {
        if (RingMid is null) return;
        var c = Plastic(Parse(ColorHex));
        RingLight.Color = Mix(c, Colors.White, 0.35);
        RingMid.Color = c;
        RingDark.Color = Mix(c, Colors.Black, 0.55);
        HaloInner.Color = Color.FromArgb(0x8C, c.R, c.G, c.B);
        HaloOuter.Color = Color.FromArgb(0x00, c.R, c.G, c.B);
        Halo.Visibility = PluggedRing.Visibility = IsPlugged ? Visibility.Visible : Visibility.Collapsed;
        UnknownBadge.Visibility = IsUnknown ? Visibility.Visible : Visibility.Collapsed;
    }

    private static Color Parse(string? hex)
    {
        var rgb = hex is { Length: 7 } && uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var v) ? v : 0x8C8389u;
        return Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    /// <summary>Driver colors are pure RGB (#00FF00, #0000FF). Real jacks are matte plastic: same hue, a little less saturation and light.</summary>
    private static Color Plastic(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        if (max - min < 0.05) return c; // gray, black, white: as reported
        double s = (max - min) / max * 0.72, v = max * 0.86;
        byte Ch(double x) => (byte)Math.Round(255 * v * (1 - s * (max - x) / (max - min)));
        return Color.FromArgb(0xFF, Ch(r), Ch(g), Ch(b));
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromArgb(0xFF,
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
