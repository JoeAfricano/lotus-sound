using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace LotusSound.App;

/// <summary>
/// Animations of Lotus Sound. All of them are short, run only on screen and only when Windows has "Animation effects" on
/// (master prompt rule 3): nothing loops, nothing runs in the background.
/// </summary>
public static class Motion
{
    public static bool Enabled
    {
        get
        {
            try { return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled; }
            catch (Exception) { return true; }
        }
    }

    // Cards of a page come in one after the other the first time the page is shown.
    public static readonly DependencyProperty StaggerProperty = DependencyProperty.RegisterAttached(
        "Stagger", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnStaggerChanged));
    public static bool GetStagger(DependencyObject o) => (bool)o.GetValue(StaggerProperty);
    public static void SetStagger(DependencyObject o, bool value) => o.SetValue(StaggerProperty, value);

    private static void OnStaggerChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not Panel panel || e.NewValue is not true || !Enabled) return;
        panel.ChildrenTransitions = [new EntranceThemeTransition { FromVerticalOffset = 26, IsStaggeringEnabled = true }];
    }

    // A card rises a little under the mouse (Translation with an implicit transition: composition only, no timer).
    public static readonly DependencyProperty LiftProperty = DependencyProperty.RegisterAttached(
        "Lift", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnLiftChanged));
    public static bool GetLift(DependencyObject o) => (bool)o.GetValue(LiftProperty);
    public static void SetLift(DependencyObject o, bool value) => o.SetValue(LiftProperty, value);

    private static void OnLiftChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not UIElement element || e.NewValue is not true || !Enabled) return;
        element.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(180) };
        element.PointerEntered += (_, _) => element.Translation = new Vector3(0, -4, 0);
        element.PointerExited += (_, _) => element.Translation = Vector3.Zero;
        element.PointerCanceled += (_, _) => element.Translation = Vector3.Zero;
    }

    /// <summary>Page change: slides in from the side of the tab that was clicked.</summary>
    public static TransitionCollection PageEntrance(int direction) =>
        Enabled ? [new EntranceThemeTransition { FromHorizontalOffset = 48 * Math.Sign(direction), FromVerticalOffset = direction == 0 ? 18 : 0 }] : [];
}
