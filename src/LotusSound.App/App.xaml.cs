using System.Globalization;
using System.Reflection;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Infrastructure.Audio;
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
        if (!first) { Environment.Exit(0); return; }

        var paths = AppPaths.Resolve(dev);
        LogSetup.Configure(paths.LogsFolder);
        var display = typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "LotusSoundDisplayVersion")?.Value ?? "?";
        Log.Information("Lotus Sound {Version} starting (dev={Dev}, data={Data})", display, dev, paths.Root);

        // --lang=en-US / --lang=pt-BR (screen tests); otherwise the Windows display language.
        var language = cmd.FirstOrDefault(a => a.StartsWith("--lang=", StringComparison.Ordinal))?["--lang=".Length..]
            ?? CultureInfo.CurrentUICulture.Name;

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
        collection.AddSingleton(sp => new ShellViewModel(sp.GetRequiredService<ITextCatalog>(), sp.GetRequiredService<OperationJournal>(), processStart, display));
        services = collection.BuildServiceProvider();

        try
        {
            window = new MainWindow(services.GetRequiredService<ShellViewModel>(), services.GetRequiredService<HomeViewModel>(), services.GetRequiredService<DriversViewModel>(), services.GetRequiredService<ConnectionsViewModel>(), services.GetRequiredService<RetaskViewModel>());
            window.Closed += (_, _) => { Log.Information("Lotus Sound closed"); Log.CloseAndFlush(); };
            window.Activate();
        }
        catch (Exception ex)
        {
            LogSetup.Error(ex, "Lotus Sound could not open its window");
            Log.CloseAndFlush();
            throw;
        }
    }
}
