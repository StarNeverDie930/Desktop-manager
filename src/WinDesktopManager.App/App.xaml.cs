using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using WinDesktopManager.Kernel;
using WinDesktopManager.Platform.Windows;
using WinDesktopManager.Plugin.Abstractions;
using WinDesktopManager.Plugin.Clock;
using WinDesktopManager.Plugin.Runtime;
using WinDesktopManager.Plugin.Shortcuts;
using WinDesktopManager.Plugin.Wallpaper;

namespace WinDesktopManager.App;

public partial class App : Application
{
    private static MainWindow? _mainWindow;
    private readonly ServiceProvider _services;

    public App()
    {
        InitializeComponent();
        _services = ConfigureServices().BuildServiceProvider();
        UnhandledException += (_, args) =>
        {
            System.Diagnostics.Debug.WriteLine(args.Exception);
            TryWriteCrashLog(args.Exception);
            args.Handled = true;
        };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        RuntimeTrace.Write("OnLaunched begin");
        _mainWindow = _services.GetRequiredService<MainWindow>();
        _mainWindow.ShowDashboard();
        try
        {
            await _mainWindow.InitializeAsync();
            RuntimeTrace.Write("OnLaunched initialized");
        }
        catch (Exception exception)
        {
            RuntimeTrace.Write($"OnLaunched failed: {exception}");
            System.Diagnostics.Debug.WriteLine(exception);
            _mainWindow.ShowInitializationError(exception);
        }
    }

    public static void RequestActivation()
    {
        _mainWindow?.DispatcherQueue.TryEnqueue(() => _mainWindow.ShowDashboard());
    }

    private static void TryWriteCrashLog(Exception exception)
    {
        try
        {
            var logDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinDesktopManager",
                "Logs");
            Directory.CreateDirectory(logDirectory);
            File.AppendAllText(Path.Combine(logDirectory, "unhandled.log"),
                $"{DateTimeOffset.Now:O}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never replace the original failure.
        }
    }

    private static ServiceCollection ConfigureServices()
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddDebug());
        services.AddSingleton<CardRegistry>();
        services.AddSingleton<ICardRegistry>(provider => provider.GetRequiredService<CardRegistry>());
        services.AddSingleton<CommandRegistry>();
        services.AddSingleton<ICommandRegistry>(provider => provider.GetRequiredService<CommandRegistry>());
        services.AddSingleton<IPluginScheduler, PluginScheduler>();
        services.AddSingleton<IPluginEventBus, PluginEventBus>();
        services.AddSingleton<IPluginPlatform, WindowsPluginPlatform>();
        services.AddSingleton<SqliteStateStore>();
        services.AddSingleton<IHotkeyService, HotkeyService>();
        services.AddSingleton<PluginManager>(provider =>
        {
            var cards = provider.GetRequiredService<ICardRegistry>();
            var commands = provider.GetRequiredService<ICommandRegistry>();
            var scheduler = provider.GetRequiredService<IPluginScheduler>();
            var events = provider.GetRequiredService<IPluginEventBus>();
            var platform = provider.GetRequiredService<IPluginPlatform>();
            var store = provider.GetRequiredService<SqliteStateStore>();
            var loggerFactory = provider.GetRequiredService<ILoggerFactory>();
            return new PluginManager(pluginId => new PluginExecutionScope(pluginId,
                new PluginLogger(loggerFactory.CreateLogger($"Plugin.{pluginId}")),
                store.ForPlugin(pluginId), cards, commands, scheduler, events, platform));
        });
        services.AddSingleton<MainWindow>();
        return services;
    }

    private sealed class PluginLogger(ILogger logger) : IPluginLogger
    {
        public void Log(PluginLogLevel level, string message, Exception? exception = null)
#pragma warning disable CA1848, CA1873
            => logger.Log(level switch
            {
                PluginLogLevel.Trace => LogLevel.Trace,
                PluginLogLevel.Debug => LogLevel.Debug,
                PluginLogLevel.Information => LogLevel.Information,
                PluginLogLevel.Warning => LogLevel.Warning,
                PluginLogLevel.Error => LogLevel.Error,
                PluginLogLevel.Critical => LogLevel.Critical,
                _ => LogLevel.None
            }, exception, "{PluginMessage}", message);
#pragma warning restore CA1848, CA1873
    }
}
