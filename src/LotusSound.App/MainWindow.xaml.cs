using LotusSound.App.Views;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App;

public sealed partial class MainWindow : Window
{
    // One view per section, created on first visit and kept (master prompt: "uma página por seção, em cache").
    private readonly Dictionary<string, UIElement> views = [];

    private readonly LotusSound.Core.Profiles.SoundProfilesViewModel profiles;
    private readonly HomeViewModel home;
    private readonly DriversViewModel drivers;
    private readonly ConnectionsViewModel connections;
    private readonly RetaskViewModel retask;
    private readonly SettingsViewModel settings;
    private readonly LotusSound.Core.QuickSwitch.QuickSwitchService quick;
    private readonly LotusSound.Core.QuickSwitch.OutputLockService outputLock;
    private readonly MixerViewModel mixer;
    private readonly EqualizerViewModel equalizer;
    private readonly AutomationViewModel automation;
    private readonly Func<HealthView> healthView;
    private readonly MaintenanceViewModel maintenance;
    private readonly AutomationHost automationHost;
    private int currentIndex = -1;

    public MainWindow(ShellViewModel viewModel, HomeViewModel home, DriversViewModel drivers, ConnectionsViewModel connections, RetaskViewModel retask,
        SettingsViewModel settings, LotusSound.Core.QuickSwitch.QuickSwitchService quick, LotusSound.Core.QuickSwitch.OutputLockService outputLock, MixerViewModel mixer, EqualizerViewModel equalizer,
        AutomationViewModel automation, Func<Microsoft.UI.Dispatching.DispatcherQueue, AutomationHost> automationHost, Func<HealthView> healthView, MaintenanceViewModel maintenance,
        LotusSound.Core.Profiles.SoundProfilesViewModel profiles)
    {
        ViewModel = viewModel;
        this.home = home;
        this.profiles = profiles;
        this.drivers = drivers;
        this.connections = connections;
        this.retask = retask;
        this.settings = settings;
        this.quick = quick;
        this.outputLock = outputLock;
        this.mixer = mixer;
        this.equalizer = equalizer;
        this.automation = automation;
        this.healthView = healthView;
        this.maintenance = maintenance;
        this.automationHost = automationHost(DispatcherQueue);
        settings.TrayModeChanged += (_, _) => automation.Apply();
        InitializeComponent();
        Title = viewModel.AppName;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 820));
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "LotusSound.ico"));

        foreach (var section in viewModel.Items)
        {
            var item = new NavigationViewItem { Content = new TabHeader(section.Glyph, section.Title), Tag = section.Key };
            AutomationProperties.SetAutomationId(item, section.AutomationId);
            AutomationProperties.SetName(item, section.Title);
            Nav.MenuItems.Add(item);
        }
        Nav.SelectedItem = Nav.MenuItems[0];
        SetUpTray();
    }

    public ShellViewModel ViewModel { get; }

    /// <summary>Each tab has its own art in the background (see tools\Make-Backgrounds.ps1); it fades in only when Windows animations are on.</summary>
    private void ShowBackdrop(string key)
    {
        var uri = new Uri($"ms-appx:///Assets/Background-{key}.png");
        if (Backdrop.Source is Microsoft.UI.Xaml.Media.Imaging.BitmapImage { UriSource: { } now } && now == uri) return;
        Backdrop.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(uri);
        if (!Motion.Enabled) return;
        var fade = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { From = 0.35, To = 1, Duration = TimeSpan.FromMilliseconds(320) };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(fade, Backdrop);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fade, "Opacity");
        var board = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
        board.Children.Add(fade);
        board.Begin();
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string key } item) return;
        var section = ViewModel.Find(key);
        foreach (var other in Nav.MenuItems.OfType<NavigationViewItem>()) (other.Content as TabHeader)?.SetSelected(other == item);
        ViewModel.Selected = section;
        if (!views.TryGetValue(key, out var view))
            views[key] = view = key switch
            {
                Sections.Home => new HomeView(home, retask, connections, () => quick.TargetsAsync(CancellationToken.None), t => SwitchAsync(t), () => Nav.SelectedItem = Nav.MenuItems[1],
                    profiles, () => WinRT.Interop.WindowNative.GetWindowHandle(this)),
                Sections.Connections => new HomeView(home, retask, new ConnectionsView(connections, retask, embedded: true)),
                Sections.Sound => new SoundView(mixer, equalizer, equalizer.Text, () => WinRT.Interop.WindowNative.GetWindowHandle(this)),
                Sections.Help => new HelpView(equalizer.Text, healthView(), new DriversView(drivers), drivers.Heading, drivers.Tagline),
                Sections.Settings => new SettingsView(settings, new AutomationView(automation), () => new MaintenanceView(maintenance)),
                _ => new SectionView(section, ViewModel),
            };
        // The new page comes in from the side of the tab that was clicked.
        var index = Nav.MenuItems.IndexOf(item);
        SectionHost.ContentTransitions = Motion.PageEntrance(currentIndex < 0 ? 0 : index - currentIndex);
        currentIndex = index;
        SectionHost.Content = view;
        ShowBackdrop(key);
    }
}
