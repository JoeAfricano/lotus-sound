using System.Globalization;
using System.Reflection;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Infrastructure.Audio;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;
using LotusSound.Core.Localization;
using LotusSound.Core.ViewModels;
using LotusSound.Infrastructure;
using LotusSound.Infrastructure.Data;
using LotusSound.Infrastructure.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Serilog;

namespace LotusSound.App;

public partial class App : Application
{
    private readonly DateTimeOffset processStart = DateTimeOffset.UtcNow;
    private ServiceProvider? services;
    private Window? window;
    private Mutex? single;
    private EventWaitHandle? show;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => { Log.Error(e.Exception, "Unhandled UI exception; Lotus Sound keeps running"); e.Handled = true; };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var cmd = Environment.GetCommandLineArgs();
        var dev = cmd.Contains("--dev-instance");
        // One Lotus Sound at a time; the development build has its own name so it can run next to an installed one.
        single = new Mutex(true, dev ? @"Local\LotusSound.App.Dev" : @"Local\LotusSound.App", out var first);
        // A second launch asks the running one to show its window (it may be hidden in the tray), then leaves.
        show = new EventWaitHandle(false, EventResetMode.AutoReset, dev ? @"Local\LotusSound.App.Dev.Show" : @"Local\LotusSound.App.Show");
        if (!first) { Foreground.AllowOthers(); show.Set(); Environment.Exit(0); return; }

        var paths = AppPaths.Resolve(dev);
        LogSetup.Configure(paths.LogsFolder);
        var display = typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "LotusSoundDisplayVersion")?.Value ?? "?";
        Log.Information("Lotus Sound {Version} starting (dev={Dev}, data={Data})", display, dev, paths.Root);

        // --lang=en-US / --lang=pt-BR (screen tests); otherwise the Windows display language.
        // Language: --lang (screen tests) > the choice in Configurações > the Windows display language.
        string? savedLanguage = null;
        try { savedLanguage = new SqliteSettingsStore(new SqliteDatabase(paths.DatabasePath)).Get(MaintenanceViewModel.LanguageKey); }
        catch (Exception ex) { Log.Warning(ex, "Language setting not read"); }
        var language = MaintenanceViewModel.Resolve(cmd.FirstOrDefault(a => a.StartsWith("--lang=", StringComparison.Ordinal))?["--lang=".Length..], savedLanguage, CultureInfo.CurrentUICulture.Name);

        var collection = new ServiceCollection();
        collection.AddSingleton(paths);
        collection.AddSingleton(TimeProvider.System);
        collection.AddSingleton<ITextCatalog>(new TextCatalog(language));
        collection.AddSingleton<IUiDispatcher>(new UiDispatcher(DispatcherQueue.GetForCurrentThread()));
        collection.AddSingleton(new SqliteDatabase(paths.DatabasePath));
        collection.AddSingleton<IOperationStore, SqliteOperationStore>();
        collection.AddSingleton<OperationJournal>();
        collection.AddSingleton<IAppLog, SerilogAppLog>();
        if (Environment.GetEnvironmentVariable(FileAudioReader.Variable) is { Length: > 0 } fake && dev)
        {
            var file = new FileAudioReader(fake);
            collection.AddSingleton<IAudioEndpointReader>(file);
            collection.AddSingleton<IAudioChangeSource>(file);
        }
        else
        {
            collection.AddSingleton<IAudioEndpointReader, CoreAudioReader>();
            collection.AddSingleton<IAudioChangeSource, CoreAudioChangeSource>();
        }
        collection.AddSingleton<HomeViewModel>();
        collection.AddSingleton<LotusSound.Core.Connections.IPortDeclarationStore, SqlitePortDeclarationStore>();
        collection.AddSingleton<ConnectionsViewModel>();
        collection.AddSingleton<LotusSound.Core.Realtek.IRealtekDeviceReader, LotusSound.Infrastructure.Realtek.RealtekRegistryReader>();
        collection.AddSingleton<LotusSound.Core.Realtek.ILearnedRetaskStore, LotusSound.Infrastructure.Realtek.SqliteLearnedRetaskStore>();
        collection.AddSingleton<LotusSound.Core.Realtek.IRealtekConsole, LotusSound.Infrastructure.Realtek.RealtekConsoleAutomation>();
        collection.AddSingleton(sp => new LotusSound.Core.Realtek.RetaskService(sp.GetRequiredService<LotusSound.Core.Realtek.IRealtekDeviceReader>(), sp.GetRequiredService<LotusSound.Core.Realtek.IRealtekConsole>(),
            sp.GetRequiredService<LotusSound.Core.Realtek.ILearnedRetaskStore>(), sp.GetRequiredService<IAudioEndpointReader>(), sp.GetRequiredService<OperationJournal>(), TimeProvider.System));
        collection.AddSingleton<RetaskViewModel>();
        if (Environment.GetEnvironmentVariable(FileAudioReader.Variable) is { Length: > 0 } && dev)
            collection.AddSingleton<LotusSound.Core.Drivers.IPcInventoryReader, LotusSound.Infrastructure.Drivers.FakePcInventoryReader>();
        else
            collection.AddSingleton<LotusSound.Core.Drivers.IPcInventoryReader, LotusSound.Infrastructure.Drivers.RegistryPcInventoryReader>();
        collection.AddSingleton<DriversViewModel>();
        collection.AddSingleton<ISettingsStore, SqliteSettingsStore>();
        if (Environment.GetEnvironmentVariable(FileAudioReader.Variable) is { Length: > 0 } && dev)
            collection.AddSingleton<LotusSound.Core.QuickSwitch.IDefaultOutputSetter, NoDefaultOutputSetter>(); // screen tests never change the real default
        else
            collection.AddSingleton<LotusSound.Core.QuickSwitch.IDefaultOutputSetter, PolicyConfigDefaultSetter>();
        collection.AddSingleton<LotusSound.Core.QuickSwitch.IConfirmationSound, ConfirmationBeep>();
        collection.AddSingleton(sp => new LotusSound.Core.QuickSwitch.QuickSwitchService(sp.GetRequiredService<IAudioEndpointReader>(), sp.GetRequiredService<LotusSound.Core.QuickSwitch.IDefaultOutputSetter>(),
            sp.GetRequiredService<LotusSound.Core.Realtek.RetaskService>(), sp.GetRequiredService<LotusSound.Core.QuickSwitch.IConfirmationSound>(), sp.GetRequiredService<OperationJournal>(), TimeProvider.System));
        var fakeAudio = Environment.GetEnvironmentVariable(FileAudioReader.Variable) is { Length: > 0 } && dev;
        // The lock listens on its own change source, so leaving Início (which stops the shared one) never stops the lock.
        collection.AddSingleton(sp => new LotusSound.Core.QuickSwitch.OutputLockService(sp.GetRequiredService<IAudioEndpointReader>(),
            fakeAudio ? sp.GetRequiredService<IAudioChangeSource>() : new CoreAudioChangeSource(), sp.GetRequiredService<LotusSound.Core.QuickSwitch.IDefaultOutputSetter>(),
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<OperationJournal>(), TimeProvider.System, sp.GetRequiredService<LotusSound.Core.QuickSwitch.QuickSwitchService>()));
        // Development instance: start-with-Windows stays in memory, the real Run key is never touched.
        collection.AddSingleton<IStartupRegistration>(dev ? new LotusSound.Infrastructure.Startup.MemoryStartup()
            : new LotusSound.Infrastructure.Startup.RunKeyStartup(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "LotusSound.App.exe")));
        collection.AddSingleton<LotusSound.Core.Mixer.IAudioSessionBackend>(fakeAudio ? new LotusSound.Infrastructure.Audio.FakeAudioSessions() : new LotusSound.Infrastructure.Audio.CoreAudioSessions());
        collection.AddSingleton<MixerViewModel>();
        collection.AddSingleton<LotusSound.Core.Eq.IApoHost>(fakeAudio ? new LotusSound.Infrastructure.Eq.FakeApoHost(Path.Combine(paths.Root, "fake-apo"))
            : new LotusSound.Infrastructure.Eq.ApoHost(paths.ElevatedRequestsFolder, Path.Combine(AppContext.BaseDirectory, "LotusSound.Elevated.exe"), dev));
        collection.AddSingleton(sp => new LotusSound.Core.Eq.EqualizerService(sp.GetRequiredService<LotusSound.Core.Eq.IApoHost>(), sp.GetRequiredService<OperationJournal>(),
            sp.GetRequiredService<IAppLog>(), paths.BackupsFolder));
        collection.AddSingleton(sp => new EqualizerViewModel(sp.GetRequiredService<LotusSound.Core.Eq.EqualizerService>(), sp.GetRequiredService<LotusSound.Core.Eq.IApoHost>(),
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<ITextCatalog>(), Environment.OSVersion.Version.ToString()));
        collection.AddSingleton<SettingsViewModel>();
        collection.AddSingleton(sp => new LotusSound.Core.Automation.AutomationEngine(new LotusSound.Core.Automation.AutomationActions(
            sp.GetRequiredService<LotusSound.Core.QuickSwitch.QuickSwitchService>(), sp.GetRequiredService<LotusSound.Core.Mixer.IAudioSessionBackend>(),
            sp.GetRequiredService<LotusSound.Core.Eq.EqualizerService>(), sp.GetRequiredService<LotusSound.Core.Eq.IApoHost>(), sp.GetRequiredService<ISettingsStore>(),
            k => sp.GetRequiredService<ITextCatalog>()[k]), TimeProvider.System, sp.GetRequiredService<IAppLog>()));
        collection.AddSingleton(sp => new AutomationViewModel(sp.GetRequiredService<LotusSound.Core.Automation.AutomationEngine>(), sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<ITextCatalog>(), () => sp.GetRequiredService<SettingsViewModel>().TrayEnabled));
        // Automation follows Windows audio events on its own source (a quiet one in screen tests).
        Func<Microsoft.UI.Dispatching.DispatcherQueue, AutomationHost> automationHost = queue => new AutomationHost(services!.GetRequiredService<LotusSound.Core.Automation.AutomationEngine>(),
            services!.GetRequiredService<AutomationViewModel>(), services!.GetRequiredService<IAudioEndpointReader>(), fakeAudio ? new QuietChanges() : new CoreAudioChangeSource(), queue);
        collection.AddSingleton<LotusSound.Core.Health.ISoundPlayer>(fakeAudio ? new LotusSound.Infrastructure.Health.SilentSoundPlayer() : new LotusSound.Infrastructure.Health.WinmmSoundPlayer());
        collection.AddSingleton(sp => new HealthViewModel(sp.GetRequiredService<IAudioEndpointReader>(), sp.GetRequiredService<LotusSound.Core.Connections.IPortDeclarationStore>(),
            sp.GetRequiredService<LotusSound.Core.Realtek.ILearnedRetaskStore>(), sp.GetRequiredService<LotusSound.Core.Eq.IApoHost>(), sp.GetRequiredService<OperationJournal>(),
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<ITextCatalog>(), sp.GetRequiredService<LotusSound.Core.Health.ISoundPlayer>(), sp.GetRequiredService<IAppLog>(), TimeProvider.System, sp.GetRequiredService<LotusSound.Core.Health.IDisconnectStore>()));
        // Saúde, desconexões: counted while the app runs (window or tray), by Windows events only.
        collection.AddSingleton<LotusSound.Core.Health.IDisconnectStore, SqliteDisconnectStore>();
        collection.AddSingleton(sp => new LotusSound.Core.Health.DisconnectWatcher(sp.GetRequiredService<IAudioEndpointReader>(), fakeAudio ? new QuietChanges() : new CoreAudioChangeSource(),
            sp.GetRequiredService<LotusSound.Core.Health.IDisconnectStore>(), sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<OperationJournal>(), sp.GetRequiredService<IAppLog>(), TimeProvider.System));
        // Restaurar tudo (M11): every step checks itself; nothing here touches the Realtek jacks or the default output.
        collection.AddSingleton(sp => new MaintenanceViewModel(sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<ITextCatalog>(), sp.GetRequiredService<OperationJournal>(), () =>
        {
            var lockService = sp.GetRequiredService<LotusSound.Core.QuickSwitch.OutputLockService>();
            var startup = sp.GetRequiredService<IStartupRegistration>();
            var automation = sp.GetRequiredService<AutomationViewModel>();
            var mixer = sp.GetRequiredService<MixerViewModel>();
            var store = sp.GetRequiredService<ISettingsStore>();
            return
            [
                new("lock", async c => { if (!lockService.IsEnabled) return CheckResult.Ok("nothing"); await lockService.SetEnabledAsync(false, c); sp.GetRequiredService<SettingsViewModel>().UpdateLockText(); return lockService.IsEnabled ? CheckResult.Failure("still on") : CheckResult.Ok(); }),
                new("startup", _ => { if (!startup.IsEnabled) return Task.FromResult(CheckResult.Ok("nothing")); startup.SetEnabled(false); return Task.FromResult(startup.IsEnabled ? CheckResult.Failure("still on") : CheckResult.Ok()); }),
                new("automation", _ => { if (!automation.Enabled) return Task.FromResult(CheckResult.Ok("nothing")); automation.Enabled = false; return Task.FromResult(store.Get(LotusSound.Core.Automation.AutomationStore.EnabledKey) == "0" ? CheckResult.Ok() : CheckResult.Failure("still on")); }),
                new("chatmix", async _ => { if (mixer.Mix == 0 && (store.Get(MixerViewModel.OriginalsKey) ?? "{}") is "{}" or "") return CheckResult.Ok("nothing"); await mixer.RefreshAsync(); await mixer.ResetMixAsync(); return mixer.Mix == 0 ? CheckResult.Ok() : CheckResult.Failure("not centred"); }),
                new("equalizer", c => sp.GetRequiredService<LotusSound.Core.Eq.EqualizerService>().RemoveAsync(c)),
            ];
        }, new LotusSound.Core.Maintenance.UpdateService(new LotusSound.Infrastructure.Maintenance.HttpFetcher(),
            typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "LotusSoundRepository")?.Value,
            typeof(App).Assembly.GetName().Version ?? new Version(0, 0)), Path.Combine(paths.Root, "updates")));
        // Saúde: the report carries the app version, the Windows build and the audio drivers read by the Drivers part.
        Func<Views.HealthView> healthView = () =>
        {
            var health = services!.GetRequiredService<HealthViewModel>();
            var eq = services!.GetRequiredService<EqualizerViewModel>();
            return new Views.HealthView(health, () => eq.CurrentPreset(), () =>
            {
                var drivers = new List<string>();
                try { drivers.AddRange(services!.GetRequiredService<LotusSound.Core.Drivers.IPcInventoryReader>().Read().Audio.Select(d => $"{d.Name} {d.Version}")); }
                catch (Exception ex) { Log.Warning(ex, "Report: drivers not read"); }
                return health.Report(display, Environment.OSVersion.Version.ToString(), drivers);
            }, Path.Combine(paths.Root, "reports"));
        };
        collection.AddSingleton(sp => new ShellViewModel(sp.GetRequiredService<ITextCatalog>(), sp.GetRequiredService<OperationJournal>(), processStart, display));
        services = collection.BuildServiceProvider();

        try
        {
            var main = new MainWindow(services.GetRequiredService<ShellViewModel>(), services.GetRequiredService<HomeViewModel>(), services.GetRequiredService<DriversViewModel>(), services.GetRequiredService<ConnectionsViewModel>(), services.GetRequiredService<RetaskViewModel>(),
                services.GetRequiredService<SettingsViewModel>(), services.GetRequiredService<LotusSound.Core.QuickSwitch.QuickSwitchService>(),
                services.GetRequiredService<LotusSound.Core.QuickSwitch.OutputLockService>(), services.GetRequiredService<MixerViewModel>(), services.GetRequiredService<EqualizerViewModel>(),
                services.GetRequiredService<AutomationViewModel>(), automationHost, healthView, services.GetRequiredService<MaintenanceViewModel>());
            window = main;
            var queue = DispatcherQueue.GetForCurrentThread();
            // Waits on a kernel event (no polling) for "show yourself" from a second launch.
            var wait = ThreadPool.RegisterWaitForSingleObject(show!, (_, _) => queue.TryEnqueue(main.ShowFromTray), null, Timeout.Infinite, false);
            window.Closed += (_, _) => { wait.Unregister(null); Log.Information("Lotus Sound closed"); Log.CloseAndFlush(); };
            _ = services.GetRequiredService<LotusSound.Core.Health.DisconnectWatcher>().StartAsync();
            if (cmd.Contains("--tray") && main.StartInTray()) Log.Information("Started hidden in the tray (start with Windows)");
            else
            {
                window.Activate();
                Foreground.Bring(WinRT.Interop.WindowNative.GetWindowHandle(window)); // open in front, never behind other windows
            }
        }
        catch (Exception ex)
        {
            LogSetup.Error(ex, "Lotus Sound could not open its window");
            Log.CloseAndFlush();
            throw;
        }
    }
}
