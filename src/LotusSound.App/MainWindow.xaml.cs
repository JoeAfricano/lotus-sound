using LotusSound.App.Views;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace LotusSound.App;

public sealed partial class MainWindow : Window
{
    // One view per section, created on first visit and kept (master prompt: "uma página por seção, em cache").
    private readonly Dictionary<string, UIElement> views = [];

    private readonly HomeViewModel home;

    public MainWindow(ShellViewModel viewModel, HomeViewModel home)
    {
        ViewModel = viewModel;
        this.home = home;
        InitializeComponent();
        Title = viewModel.AppName;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1240, 800));
        if (Motion.Enabled)
            SectionHost.ContentTransitions = [new EntranceThemeTransition { FromVerticalOffset = 14, IsStaggeringEnabled = false }];

        foreach (var section in viewModel.Items)
        {
            var item = new NavigationViewItem { Content = section.Title, Tag = section.Key, Icon = new FontIcon { Glyph = section.Glyph } };
            AutomationProperties.SetAutomationId(item, section.AutomationId);
            AutomationProperties.SetName(item, section.Title);
            Nav.MenuItems.Add(item);
        }
        Nav.SelectedItem = Nav.MenuItems[0];
    }

    public ShellViewModel ViewModel { get; }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string key }) return;
        var section = ViewModel.Find(key);
        ViewModel.Selected = section;
        if (!views.TryGetValue(key, out var view))
            views[key] = view = key == Sections.Home ? new HomeView(home) : new SectionView(section, ViewModel);
        SectionHost.Content = view;
    }
}
