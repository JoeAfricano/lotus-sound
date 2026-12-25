using LotusSound.Core.Profiles;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;

namespace LotusSound.App;

/// <summary>
/// Draws a profile cover: "art:palette:motif" = the preset palettes with a motif (waves, rings, stripes, plain);
/// "file:name" = the player's own image from the covers folder (falls back to art if it is gone).
/// </summary>
public static class CoverArt
{
    public static FrameworkElement Build(string cover, double width, double height, string coversFolder)
    {
        var root = new Grid { Width = width, Height = height };
        if (cover.StartsWith("file:", StringComparison.Ordinal))
        {
            var path = System.IO.Path.Combine(coversFolder, System.IO.Path.GetFileName(cover[5..]));
            if (File.Exists(path))
            {
                root.Background = new ImageBrush { ImageSource = new BitmapImage(new Uri(path)) { DecodePixelWidth = (int)(width * 2) }, Stretch = Stretch.UniformToFill };
                root.Children.Add(new Rectangle { Fill = Shade() }); // keeps the name readable over any picture
                return root;
            }
            cover = SoundProfile.Art(0, 0);
        }
        var parts = cover.Split(':');
        var palette = parts.Length > 1 ? parts[1] : "neutral";
        var motif = parts.Length > 2 ? parts[2] : "plain";
        root.Background = PresetLook.Cover(palette);
        var canvas = new Canvas { Width = width, Height = height, IsHitTestVisible = false };
        var ink = new SolidColorBrush(ColorHelper.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        switch (motif)
        {
            case "waves":
                for (var k = 0; k < 4; k++)
                {
                    var line = new Polyline { Stroke = ink, StrokeThickness = 1.6, Opacity = 1 - k * 0.18 };
                    for (var x = 0.0; x <= width; x += 4)
                        line.Points.Add(new(x, height * (0.45 + k * 0.13) + Math.Sin(x / width * Math.PI * 3 + k) * height * 0.08));
                    canvas.Children.Add(line);
                }
                break;
            case "rings":
                for (var k = 1; k <= 5; k++)
                {
                    var r = height * 0.28 * k;
                    var e = new Ellipse { Width = 2 * r, Height = 2 * r, Stroke = ink, StrokeThickness = 1.4 };
                    Canvas.SetLeft(e, width * 0.82 - r); Canvas.SetTop(e, height * 0.85 - r);
                    canvas.Children.Add(e);
                }
                break;
            case "stripes":
                for (var x = -height; x < width; x += 14)
                    canvas.Children.Add(new Line { X1 = x, Y1 = height, X2 = x + height, Y2 = 0, Stroke = ink, StrokeThickness = 1, Opacity = 0.6 });
                break;
        }
        root.Children.Add(canvas);
        if (parts.Length > 3) root.Children.Add(Illustration(parts[3], width, height));
        return root;
    }

    /// <summary>The big drawing on the right of the cover: a soft glow, the picture in white, a little tilt. Icons come from the Windows
    /// icon font (always there); the crosshair and the lotus are drawn here.</summary>
    public static FrameworkElement Illustration(string art, double width, double height)
    {
        var size = height * 0.78;
        var host = new Grid { Width = width, Height = height, IsHitTestVisible = false };
        if (art == "none") return host;
        var glow = new Ellipse { Width = size * 1.5, Height = size * 1.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, -size * 0.2, 0) };
        var g = new RadialGradientBrush();
        g.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x55, 0xFF, 0xFF, 0xFF), Offset = 0 });
        g.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x00, 0xFF, 0xFF, 0xFF), Offset = 1 });
        glow.Fill = g;
        host.Children.Add(glow);
        var white = new SolidColorBrush(ColorHelper.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
        FrameworkElement picture = art switch
        {
            "crosshair" => Crosshair(size, white),
            "lotus" => Lotus(size, white),
            _ => new FontIcon
            {
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, Foreground = white,
                Glyph = art switch { "headphones" => "\uE7F6", "speaker" => "\uE7F5", "controller" => "\uE7FC", "music" => "\uEC4F", "film" => "\uE714",
                    "chat" => "\uE8BD", "car" => "\uE804", "moon" => "\uE708", "bolt" => "\uE945", _ => "\uE7FC" },
            },
        };
        picture.HorizontalAlignment = HorizontalAlignment.Right; picture.VerticalAlignment = VerticalAlignment.Center;
        picture.Margin = new(0, 0, width * 0.08, height * 0.08);
        picture.RenderTransformOrigin = new(0.5, 0.5);
        picture.RenderTransform = new RotateTransform { Angle = -10 };
        host.Children.Add(picture);
        return host;
    }

    private static FrameworkElement Crosshair(double size, Brush ink)
    {
        var c = new Canvas { Width = size, Height = size };
        foreach (var (r, t) in new[] { (0.46, 2.6), (0.26, 2.0) })
        {
            var e = new Ellipse { Width = size * r * 2, Height = size * r * 2, Stroke = ink, StrokeThickness = t };
            Canvas.SetLeft(e, size / 2 - size * r); Canvas.SetTop(e, size / 2 - size * r);
            c.Children.Add(e);
        }
        foreach (var (x1, y1, x2, y2) in new[] { (0.5, 0.0, 0.5, 0.3), (0.5, 0.7, 0.5, 1.0), (0.0, 0.5, 0.3, 0.5), (0.7, 0.5, 1.0, 0.5) })
            c.Children.Add(new Line { X1 = x1 * size, Y1 = y1 * size, X2 = x2 * size, Y2 = y2 * size, Stroke = ink, StrokeThickness = 2.6 });
        var dot = new Ellipse { Width = 6, Height = 6, Fill = ink };
        Canvas.SetLeft(dot, size / 2 - 3); Canvas.SetTop(dot, size / 2 - 3);
        c.Children.Add(dot);
        return c;
    }

    private static FrameworkElement Lotus(double size, Brush ink)
    {
        var c = new Canvas { Width = size, Height = size };
        foreach (var (angle, length, wide) in new[] { (0.0, 0.62, 0.24), (-30.0, 0.55, 0.21), (30.0, 0.55, 0.21), (-62.0, 0.44, 0.18), (62.0, 0.44, 0.18) })
        {
            var petal = new Ellipse { Width = size * wide, Height = size * length, Stroke = ink, StrokeThickness = 2, Fill = new SolidColorBrush(ColorHelper.FromArgb(0x22, 0xFF, 0xFF, 0xFF)) };
            petal.RenderTransform = new RotateTransform { Angle = angle, CenterX = size * wide / 2, CenterY = size * length };
            Canvas.SetLeft(petal, size / 2 - size * wide / 2); Canvas.SetTop(petal, size * 0.8 - size * length);
            c.Children.Add(petal);
        }
        c.Children.Add(new Line { X1 = size * 0.12, Y1 = size * 0.86, X2 = size * 0.88, Y2 = size * 0.86, Stroke = ink, StrokeThickness = 2 });
        return c;
    }

    private static LinearGradientBrush Shade()
    {
        var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        b.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x00, 0, 0, 0), Offset = 0.4 });
        b.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x80, 0, 0, 0), Offset = 1 });
        return b;
    }
}
