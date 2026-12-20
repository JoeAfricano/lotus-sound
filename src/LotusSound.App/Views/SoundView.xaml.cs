using LotusSound.Core.Localization;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Som: two parts in one tab (no new tab, ADR-008): Mixer and Equalizador. Each part is created once and kept.</summary>
public sealed partial class SoundView : UserControl
{
    private readonly MixerView mixer;
    private readonly ITextCatalog text;
    private readonly Func<EqualizerView> makeEq;
    private EqualizerView? eq;

    public SoundView(MixerViewModel mixerViewModel, EqualizerViewModel eqViewModel, ITextCatalog text, Func<nint> windowHandle)
    {
        this.text = text;
        Heading = mixerViewModel.Heading;
        InitializeComponent();
        mixer = new MixerView(mixerViewModel);
        makeEq = () => new EqualizerView(eqViewModel, windowHandle);
        MixerPart.Text = text["Mixer_Tab"];
        EqPart.Text = text["Eq_Tab"];
        Show(false);
    }

    public string Heading { get; }

    private void OnPart(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => Show(sender.SelectedItem == EqPart);

    private void Show(bool equalizer)
    {
        Tagline.Text = text[equalizer ? "Eq_Tagline" : "Mixer_Tagline"];
        Body.Content = equalizer ? eq ??= makeEq() : mixer;
        Scroller.ChangeView(null, 0, null, true);
    }
}
