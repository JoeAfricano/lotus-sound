using System.Globalization;
using System.Reflection;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Automation;
using LotusSound.Core.Connections;
using LotusSound.Core.Domain;
using LotusSound.Core.Drivers;
using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Core.Journal;
using LotusSound.Core.Localization;
using LotusSound.Core.Maintenance;
using LotusSound.Core.Mixer;
using LotusSound.Core.Profiles;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.Realtek;
using LotusSound.Core.ViewModels;
using LotusSound.Infrastructure.Audio;
using LotusSound.Infrastructure.Data;
using LotusSound.Infrastructure.Drivers;
using LotusSound.Infrastructure.Eq;
using LotusSound.Infrastructure.Health;
using LotusSound.Infrastructure.Logging;
using LotusSound.Infrastructure.Maintenance;
using LotusSound.Infrastructure.Realtek;
using LotusSound.Infrastructure.Startup;
using LotusSound.Infrastructure;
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
        var text = new TextCatalog(language);
        // Short labels used inside list templates, where the page's own text is out of reach.
        foreach (var key in new[] { "Tip_Mute", "Tip_Group", "Eq_RemoveBand", "Eq_PreampHeader" }) Resources[key] = text[key];
        collection.AddSingleton<ITextCatalog>(text);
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
        collection.AddSingleton<IPortDeclarationStore, SqlitePortDeclarationStore>();
        collection.AddSingleton<ConnectionsViewModel>();
        collection.AddSingleton<IRealtekDeviceReader, RealtekRegistryReader>();
        collection.AddSingleton<ILearnedRetaskStore, SqliteLearnedRetaskStore>();
        collection.AddSingleton<IRealtekConsole, RealtekConsoleAutomation>();
        collection.AddSingleton(sp => new RetaskService(sp.GetRequiredService<IRealtekDeviceReader>(), sp.GetRequiredService<IRealtekConsole>(),
            sp.GetRequiredService<ILearnedRetaskStore>(), sp.GetRequiredService<IAudioEndpointReader>(), sp.GetRequiredService<OperationJournal>(), TimeProvider.System));
        collection.AddSingleton<RetaskViewModel>();
        if (Environment.GetEnvironmentVariable(FileAudioReader.Variable) is { Length: > 0 } && dev)
            collection.AddSingleton<IPcInventoryReader, FakePcInventoryReader>();
        else
            collection.AddSingleton<IPcInventoryReader, RegistryPcInventoryReader>();
        collection.AddSingleton<DriversViewModel>();
        collection.AddSingleton<ISettingsStore, SqliteSettingsStore>();
        if (Environment.GetEnvironmentVariable(FileAudioReader.Variable) is { Length: > 0 } && dev)
            collection.AddSingleton<IDefaultOutputSetter, NoDefaultOutputSetter>(); // screen tests never change the real default
        else
            collection.AddSingleton<IDefaultOutputSetter, PolicyConfigDefaultSetter>();
        collection.AddSingleton<IConfirmationSound, ConfirmationBeep>();
        collection.AddSingleton(sp => new QuickSwitchService(sp.GetRequiredService<IAudioEndpointReader>(), sp.GetRequiredService<IDefaultOutputSetter>(),
            sp.GetRequiredService<RetaskService>(), sp.GetRequiredService<IConfirmationSound>(), sp.GetRequiredService<OperationJournal>(), TimeProvider.System));
        var fakeAudio = Environment.GetEnvironmentVariable(FileAudioReader.Variable) is { Length: > 0 } && dev;
        // The lock listens on its own change source, so leaving Início (which stops the shared one) never stops the lock.
        collection.AddSingleton(sp => new OutputLockService(sp.GetRequiredService<IAudioEndpointReader>(),
            fakeAudio ? sp.GetRequiredService<IAudioChangeSource>() : new CoreAudioChangeSource(), sp.GetRequiredService<IDefaultOutputSetter>(),
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<OperationJournal>(), TimeProvider.System, sp.GetRequiredService<QuickSwitchService>()));
        // Development instance: start-with-Windows stays in memory, the real Run key is never touched.
        collection.AddSingleton<IStartupRegistration>(dev ? new MemoryStartup()
            : new RunKeyStartup(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "LotusSound.App.exe")));
        collection.AddSingleton<IAudioSessionBackend>(fakeAudio ? new FakeAudioSessions() : new CoreAudioSessions());
        collection.AddSingleton<MixerViewModel>();
        var elevatedExe = Path.Combine(AppContext.BaseDirectory, "LotusSound.Elevated.exe");
        // Equalizer backend: the Lotus Sound engine (Experimental) when installed or when Equalizer APO is not; tests use a fake APO.
        collection.AddSingleton<IApoHost>(fakeAudio ? new FakeApoHost(Path.Combine(paths.Root, "fake-apo"))
            : new SwitchingApoHost(new EngineHost(EngineHost.DefaultFolder), new ApoHost(paths.ElevatedRequestsFolder, elevatedExe, dev), EngineSetupRunner.Available));
        var engineSetup = fakeAudio || !EngineSetupRunner.Available ? null : new EngineSetupRunner(paths.ElevatedRequestsFolder, elevatedExe, dev);
        collection.AddSingleton(sp => new EqualizerService(sp.GetRequiredService<IApoHost>(), sp.GetRequiredService<OperationJournal>(),
            sp.GetRequiredService<IAppLog>(), paths.BackupsFolder));
        collection.AddSingleton(sp => new EqualizerViewModel(sp.GetRequiredService<EqualizerService>(), sp.GetRequiredService<IApoHost>(),
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<ITextCatalog>(), Environment.OSVersion.Version.ToString())
            { Spectrum = fakeAudio ? new FakeSpectrum() : new SpectrumCapture(), Player = sp.GetRequiredService<ISoundPlayer>(),
              EngineSetup = engineSetup is null ? null : (install, endpoint) => engineSetup.RunAsync(install, endpoint, CancellationToken.None) });
        collection.AddSingleton<SettingsViewModel>();
        collection.AddSingleton<IAutomationActions>(sp => new AutomationActions(
            sp.GetRequiredService<QuickSwitchService>(), sp.GetRequiredService<IAudioSessionBackend>(),
            sp.GetRequiredService<EqualizerService>(), sp.GetRequiredService<IApoHost>(), sp.GetRequiredService<ISettingsStore>(),
            k => sp.GetRequiredService<ITextCatalog>()[k]));
        collection.AddSingleton(sp => new AutomationEngine(sp.GetRequiredService<IAutomationActions>(), TimeProvider.System, sp.GetRequiredService<IAppLog>()));
        collection.AddSingleton(sp => new SoundProfilesViewModel(sp.GetRequiredService<IAutomationActions>(), sp.GetRequiredService<QuickSwitchService>(),
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<ITextCatalog>(), sp.GetRequiredService<IAppLog>(), Path.Combine(paths.Root, "covers")));
        collection.AddSingleton(sp => new AutomationViewModel(sp.GetRequiredService<AutomationEngine>(), sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<ITextCatalog>(), () => sp.GetRequiredService<SettingsViewModel>().TrayEnabled));
        // Automation follows Windows audio events on its own source (a quiet one in screen tests).
        Func<Microsoft.UI.Dispatching.DispatcherQueue, AutomationHost> automationHost = queue => new AutomationHost(services!.GetRequiredService<AutomationEngine>(),
            services!.GetRequiredService<AutomationViewModel>(), services!.GetRequiredService<IAudioEndpointReader>(), fakeAudio ? new QuietChanges() : new CoreAudioChangeSource(), queue);
        collection.AddSingleton<ISoundPlayer>(fakeAudio ? new SilentSoundPlayer() : new WinmmSoundPlayer());
        collection.AddSingleton(sp => new HealthViewModel(sp.GetRequiredService<IAudioEndpointReader>(), sp.GetRequiredService<IPortDeclarationStore>(),
            sp.GetRequiredService<ILearnedRetaskStore>(), sp.GetRequiredService<IApoHost>(), sp.GetRequiredService<OperationJournal>(),
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<ITextCatalog>(), sp.GetRequiredService<ISoundPlayer>(), sp.GetRequiredService<IAppLog>(), TimeProvider.System, sp.GetRequiredService<IDisconnectStore>()));
        // Saúde, desconexões: counted while the app runs (window or tray), by Windows events only.
        collection.AddSingleton<IDisconnectStore, SqliteDisconnectStore>();
        collection.AddSingleton(sp => new DisconnectWatcher(sp.GetRequiredService<IAudioEndpointReader>(), fakeAudio ? new QuietChanges() : new CoreAudioChangeSource(),
            sp.GetRequiredService<IDisconnectStore>(), sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<OperationJournal>(), sp.GetRequiredService<IAppLog>(), TimeProvider.System));
        // Restaurar tudo (M11): every step checks itself; nothing here touches the Realtek jacks or the default output.
        collection.AddSingleton(sp => new MaintenanceViewModel(sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<ITextCatalog>(), sp.GetRequiredService<OperationJournal>(), () =>
        {
            var lockService = sp.GetRequiredService<OutputLockService>();
            var startup = sp.GetRequiredService<IStartupRegistration>();
            var automation = sp.GetRequiredService<AutomationViewModel>();
            var mixer = sp.GetRequiredService<MixerViewModel>();
            var store = sp.GetRequiredService<ISettingsStore>();
            return
            [
                new("lock", async c => { if (!lockService.IsEnabled) return CheckResult.Ok("nothing"); await lockService.SetEnabledAsync(false, c); sp.GetRequiredService<SettingsViewModel>().UpdateLockText(); return lockService.IsEnabled ? CheckResult.Failure("still on") : CheckResult.Ok(); }),
                new("startup", _ => { if (!startup.IsEnabled) return Task.FromResult(CheckResult.Ok("nothing")); startup.SetEnabled(false); return Task.FromResult(startup.IsEnabled ? CheckResult.Failure("still on") : CheckResult.Ok()); }),
                new("automation", _ => { if (!automation.Enabled) return Task.FromResult(CheckResult.Ok("nothing")); automation.Enabled = false; return Task.FromResult(store.Get(AutomationStore.EnabledKey) == "0" ? CheckResult.Ok() : CheckResult.Failure("still on")); }),
                new("chatmix", async _ => { if (mixer.Mix == 0 && (store.Get(MixerViewModel.OriginalsKey) ?? "{}") is "{}" or "") return CheckResult.Ok("nothing"); await mixer.RefreshAsync(); await mixer.ResetMixAsync(); return mixer.Mix == 0 ? CheckResult.Ok() : CheckResult.Failure("not centred"); }),
                new("equalizer", c => sp.GetRequiredService<EqualizerService>().RemoveAsync(c)),
            ];
            // Screen tests (fake audio) never call GitHub: no repository there.
        }, new UpdateService(new HttpFetcher(),
            fakeAudio ? null : typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "LotusSoundRepository")?.Value,
            // Development instance only: LOTUSSOUND_PRETEND_VERSION=0.9.0 shows the update flow without installing anything.
            (dev && Version.TryParse(Environment.GetEnvironmentVariable("LOTUSSOUND_PRETEND_VERSION"), out var pretend) ? pretend : null)
            ?? typeof(App).Assembly.GetName().Version ?? new Version(0, 0)), Path.Combine(paths.Root, "updates")));
        // Saúde: the report carries the app version, the Windows build and the audio drivers read by the Drivers part.
        Func<Views.HealthView> healthView = () =>
        {
            var health = services!.GetRequiredService<HealthViewModel>();
            var eq = services!.GetRequiredService<EqualizerViewModel>();
            return new Views.HealthView(health, () => eq.CurrentPreset(), () =>
            {
                var drivers = new List<string>();
                try { drivers.AddRange(services!.GetRequiredService<IPcInventoryReader>().Read().Audio.Select(d => $"{d.Name} {d.Version}")); }
                catch (Exception ex) { Log.Warning(ex, "Report: drivers not read"); }
                return health.Report(display, Environment.OSVersion.Version.ToString(), drivers);
            }, Path.Combine(paths.Root, "reports"));
        };
        collection.AddSingleton(sp => new ShellViewModel(sp.GetRequiredService<ITextCatalog>(), sp.GetRequiredService<OperationJournal>(), processStart, display));
        services = collection.BuildServiceProvider();

        try
        {
            var main = new MainWindow(services.GetRequiredService<ShellViewModel>(), services.GetRequiredService<HomeViewModel>(), services.GetRequiredService<DriversViewModel>(), services.GetRequiredService<ConnectionsViewModel>(), services.GetRequiredService<RetaskViewModel>(),
                services.GetRequiredService<SettingsViewModel>(), services.GetRequiredService<QuickSwitchService>(),
                services.GetRequiredService<OutputLockService>(), services.GetRequiredService<MixerViewModel>(), services.GetRequiredService<EqualizerViewModel>(),
                services.GetRequiredService<AutomationViewModel>(), automationHost, healthView, services.GetRequiredService<MaintenanceViewModel>(), services.GetRequiredService<SoundProfilesViewModel>());
            window = main;
            var queue = DispatcherQueue.GetForCurrentThread();
            // Waits on a kernel event (no polling) for "show yourself" from a second launch.
            var wait = ThreadPool.RegisterWaitForSingleObject(show!, (_, _) => queue.TryEnqueue(main.ShowFromTray), null, Timeout.Infinite, false);
            window.Closed += (_, _) => { wait.Unregister(null); Log.Information("Lotus Sound closed"); Log.CloseAndFlush(); };
            _ = services.GetRequiredService<DisconnectWatcher>().StartAsync();
            _ = Updater.CheckLoopAsync(services.GetRequiredService<MaintenanceViewModel>(), main);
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
