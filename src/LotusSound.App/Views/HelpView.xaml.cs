using LotusSound.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LotusSound.App.Views;

/// <summary>
/// Ajuda: "Como funciona" (a short tour of every tab), Saúde and Drivers in one tab (ADR-008). Each part is created once and kept.
/// </summary>
public sealed partial class HelpView : UserControl
{
    /// <summary>The tour, in tab order: icon and the key prefix of its title and text (Guide_N_Title, Guide_N_Text).</summary>
    private static readonly (string Glyph, string Key)[] Tour =
    [
        ("\uE80F", "Guide_1"), // Início
        ("\uE703", "Guide_2"), // Conexões
        ("\uE767", "Guide_3"), // Som › Mixer
        ("\uE9E9", "Guide_4"), // Som › Equalizador
        ("\uE95E", "Guide_5"), // Ajuda › Saúde
        ("\uE713", "Guide_6"), // Configurações
    ];

    private readonly ITextCatalog text;
    private readonly HealthView health;
    private readonly DriversView drivers;
    private readonly string driversTagline;
    private readonly UIElement guide;

    public HelpView(ITextCatalog text, HealthView health, DriversView drivers, string heading, string driversTagline)
    {
        this.text = text; this.health = health; this.drivers = drivers; this.driversTagline = driversTagline;
        InitializeComponent();
        Heading.Text = heading;
        GuidePart.Text = text["Help_Tab_Guide"];
        HealthPart.Text = text["Help_Tab_Health"];
        DriversPart.Text = text["Help_Tab_Drivers"];
        guide = BuildGuide();
        Show(GuidePart);
    }

    private void OnPart(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => Show(sender.SelectedItem);

    private void Show(SelectorBarItem? part)
    {
        Tagline.Text = part == DriversPart ? driversTagline : part == HealthPart ? text["Health_Tagline"] : text["Guide_Tagline"];
        Body.Content = part == DriversPart ? drivers : part == HealthPart ? health : guide;
        Scroller.ChangeView(null, 0, null, true);
    }

    /// <summary>One card per tab, numbered, two columns when there is room; then the safety promise and the four states.</summary>
    private UIElement BuildGuide()
    {
        var res = Application.Current.Resources;
        var root = new StackPanel { Spacing = 16 };
        var grid = new Grid { ColumnSpacing = 16, RowSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < Tour.Length; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var card = Card(i + 1, Tour[i].Glyph, text[Tour[i].Key + "_Title"], text[Tour[i].Key + "_Text"], res);
            Grid.SetRow(card, i / 2);
            Grid.SetColumn(card, i % 2);
            grid.Children.Add(card);
        }
        root.Children.Add(grid);

        var promise = new Border { Style = (Style)res["CardStyle"] };
        var body = new StackPanel { Spacing = 8 };
        var safety = new TextBlock { Text = text["Guide_Safety_Title"], Style = (Style)res["CardTitleStyle"] };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(safety, "GuideSafety");
        body.Children.Add(safety);
        body.Children.Add(new TextBlock { Text = text["Guide_Safety_Text"], TextWrapping = TextWrapping.WrapWholeWords, Foreground = (Brush)res["SecondaryTextBrush"] });
        promise.Child = body;
        root.Children.Add(promise);
        return root;
    }

    private static Border Card(int number, string glyph, string title, string body, ResourceDictionary res)
    {
        var tile = new Border { Style = (Style)res["IconTileStyle"], Child = new FontIcon { Glyph = glyph, FontSize = 18, Foreground = (Brush)res["PinkBrush"] } };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        head.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = string.Format("{0:00}", number), Style = (Style)res["EyebrowStyle"] });
        var heading = new TextBlock { Text = title, Style = (Style)res["CardTitleStyle"] };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(heading, "GuideStep" + number); // a Border has no automation peer: tag the title
        titles.Children.Add(heading);
        head.Children.Add(titles);
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(head);
        panel.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.WrapWholeWords, Foreground = (Brush)res["SecondaryTextBrush"], LineHeight = 20 });
        var card = new Border { Style = (Style)res["CardStyle"], Child = panel };
        return card;
    }
}
