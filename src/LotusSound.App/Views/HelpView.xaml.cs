using LotusSound.Core.Localization;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Ajuda: Saúde and Drivers in one tab (ADR-008). Each part is created once and kept.</summary>
public sealed partial class HelpView : UserControl
{
    private readonly ITextCatalog text;
    private readonly HealthView health;
    private readonly DriversView drivers;
    private readonly string driversTagline;

    public HelpView(ITextCatalog text, HealthView health, DriversView drivers, string heading, string driversTagline)
    {
        this.text = text; this.health = health; this.drivers = drivers; this.driversTagline = driversTagline;
        InitializeComponent();
        Heading.Text = heading;
        HealthPart.Text = text["Help_Tab_Health"];
        DriversPart.Text = text["Help_Tab_Drivers"];
        Show(false);
    }

    private void OnPart(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => Show(sender.SelectedItem == DriversPart);

    private void Show(bool showDrivers)
    {
        Tagline.Text = showDrivers ? driversTagline : text["Health_Tagline"];
        Body.Content = showDrivers ? drivers : health;
        Scroller.ChangeView(null, 0, null, true);
    }
}
