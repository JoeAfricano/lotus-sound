using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LotusSound.App;

/// <summary>
/// A top tab: a plain icon and its label. The selected tab gets a pink icon, a white semibold label, the quiet pink
/// background and the sliding indicator of the NavigationView itself. Nothing animates here; nothing loops.
/// </summary>
public sealed class TabHeader : StackPanel
{
    private readonly FontIcon icon;
    private readonly TextBlock label;

    public TabHeader(string glyph, string title)
    {
        Orientation = Orientation.Horizontal;
        Spacing = 9;
        icon = new FontIcon { Glyph = glyph, FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
        label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, FontSize = 14 };
        Children.Add(icon);
        Children.Add(label);
        SetSelected(false);
    }

    public void SetSelected(bool selected)
    {
        var res = Application.Current.Resources;
        icon.Foreground = (Brush)res[selected ? "PinkBrush" : "SecondaryTextBrush"];
        label.FontWeight = selected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
    }
}
