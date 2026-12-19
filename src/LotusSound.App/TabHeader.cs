using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LotusSound.App;

/// <summary>
/// A top tab: the icon sits in a small glass tile that lights up in the rose gradient (with a soft glow) when the tab is
/// selected. The lit layer fades in and out (opacity transition, only with Windows animations on); nothing loops.
/// </summary>
public sealed class TabHeader : StackPanel
{
    private readonly Border lit;
    private readonly Border glow;
    private readonly FontIcon icon;
    private readonly TextBlock label;

    public TabHeader(string glyph, string title)
    {
        Orientation = Orientation.Horizontal;
        Spacing = 10;
        var res = Application.Current.Resources;
        glow = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(14), Margin = new Thickness(-5), Opacity = 0, IsHitTestVisible = false };
        glow.Background = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop { Color = Windows.UI.Color.FromArgb(0x80, 0xE8, 0x6A, 0x9E), Offset = 0.2 },
                new GradientStop { Color = Windows.UI.Color.FromArgb(0x00, 0xE0, 0x40, 0x8A), Offset = 1 },
            },
        };
        var tile = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Background = (Brush)res["IconTileBrush"], BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x40, 0xF2, 0xA7, 0xBE)),
        };
        lit = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Opacity = 0,
            Background = (Brush)res["AccentGradientBrush"], BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
        };
        if (Motion.Enabled)
        {
            lit.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(220) };
            glow.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(260) };
        }
        icon = new FontIcon { Glyph = glyph, FontSize = 14, Foreground = (Brush)res["RoseBrush"] };
        var stack = new Grid { Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(glow);
        stack.Children.Add(tile);
        stack.Children.Add(lit);
        stack.Children.Add(icon);
        label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, FontSize = 14 };
        Children.Add(stack);
        Children.Add(label);
    }

    public void SetSelected(bool selected)
    {
        lit.Opacity = selected ? 1 : 0;
        glow.Opacity = selected ? 1 : 0;
        icon.Foreground = selected ? new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x1A, 0x0A, 0x12)) : (Brush)Application.Current.Resources["RoseBrush"];
        label.FontWeight = selected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
    }
}
