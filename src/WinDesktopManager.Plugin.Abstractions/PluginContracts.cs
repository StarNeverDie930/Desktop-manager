namespace WinDesktopManager.Plugin.Abstractions;

public enum PluginState
{
    Discovered,
    Incompatible,
    Disabled,
    Activating,
    Active,
    Faulted,
    Deactivating,
    RestartRequired
}

public enum PluginLogLevel { Trace, Debug, Information, Warning, Error, Critical }

public enum CardTemplateKind { Text, Image, Icon, Progress, KeyValue, Stack, Grid }

public sealed record PluginManifest(
    string Id,
    string Name,
    string Version,
    string ApiVersion,
    string EntryAssembly,
    string EntryType,
    string MinHostVersion,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> Extensions);

public sealed record PluginDescriptor(
    PluginManifest Manifest,
    string RootPath,
    PluginState State,
    string? Error = null,
    bool IsBuiltIn = false);

public sealed record PluginActivationResult(bool Succeeded, PluginState State, string? Error = null);

public readonly record struct CardSize(int Columns, int Rows)
{
    public static CardSize Small => new(1, 1);
    public static CardSize Wide => new(2, 1);
    public static CardSize Large => new(2, 2);
}

public sealed record CardDescriptor(
    string Id,
    string DisplayName,
    string Description,
    string IconKey,
    CardTemplateKind Template,
    CardSize DefaultSize,
    IReadOnlyList<CardSize> SupportedSizes,
    TimeSpan RefreshInterval);

public abstract record CardElement(string AutomationId);
public sealed record CardText(string AutomationId, string Text, string Style = "Body") : CardElement(AutomationId);
public sealed record CardImage(string AutomationId, string Source, string? AltText = null) : CardElement(AutomationId);
public sealed record CardIcon(string AutomationId, string IconKey) : CardElement(AutomationId);
public sealed record CardButton(string AutomationId, string Label, string ActionId) : CardElement(AutomationId);
public sealed record CardProgress(string AutomationId, double Value, string? Label = null) : CardElement(AutomationId);
public sealed record CardKeyValue(string AutomationId, IReadOnlyDictionary<string, string> Values) : CardElement(AutomationId);
public sealed record CardContainer(string AutomationId, CardTemplateKind Layout, IReadOnlyList<CardElement> Children) : CardElement(AutomationId);

public sealed record CardSnapshot(
    DateTimeOffset UpdatedAt,
    IReadOnlyList<CardElement> Elements,
    string? Error = null);

public sealed record CardAction(string ActionId, IReadOnlyDictionary<string, string>? Arguments = null);

public interface IPlugin
{
    ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellationToken);
    ValueTask DeactivateAsync(CancellationToken cancellationToken);
}

public interface ICardProvider
{
    CardDescriptor Descriptor { get; }
    ValueTask InitializeAsync(CancellationToken cancellationToken);
    ValueTask<CardSnapshot> GetSnapshotAsync(CancellationToken cancellationToken);
    ValueTask HandleActionAsync(CardAction action, CancellationToken cancellationToken);
}

public interface ICommandProvider
{
    string Id { get; }
    string DisplayName { get; }
    ValueTask ExecuteAsync(IReadOnlyDictionary<string, string>? arguments, CancellationToken cancellationToken);
}

public interface IPluginSettingsProvider
{
    IReadOnlyDictionary<string, string> DescribeSettings();
}

public interface IPluginCapability { string Id { get; } }

public interface IPluginContext
{
    string PluginId { get; }
    IPluginLogger Logger { get; }
    IPluginSettings Settings { get; }
    ICardRegistry Cards { get; }
    ICommandRegistry Commands { get; }
    IPluginScheduler Scheduler { get; }
    IPluginEventBus Events { get; }
    IPluginPlatform Platform { get; }
}

public interface IPluginLogger
{
    void Log(PluginLogLevel level, string message, Exception? exception = null);
}

public interface IPluginSettings
{
    ValueTask<string?> GetAsync(string key, CancellationToken cancellationToken = default);
    ValueTask SetAsync(string key, string? value, CancellationToken cancellationToken = default);
}

public interface IPluginContribution : IAsyncDisposable { }

public interface ICardRegistry
{
    IPluginContribution Register(ICardProvider provider);
    IReadOnlyList<ICardProvider> GetAll();
}

public interface ICommandRegistry
{
    IPluginContribution Register(ICommandProvider provider);
    IReadOnlyList<ICommandProvider> GetAll();
}

public interface IPluginScheduler
{
    IPluginContribution SchedulePeriodic(string jobId, TimeSpan interval, Func<CancellationToken, ValueTask> callback);
}

public interface IPluginEventBus
{
    ValueTask PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : notnull;
    IPluginContribution Subscribe<T>(Func<T, CancellationToken, ValueTask> handler) where T : notnull;
}

public interface IPluginPlatform
{
    IShortcutPlatform Shortcuts { get; }
    IWallpaperPlatform Wallpapers { get; }
}

public interface IShortcutPlatform
{
    ValueTask LaunchAsync(string target, CancellationToken cancellationToken = default);
}

public interface IWallpaperPlatform
{
    ValueTask<string?> GetCurrentAsync(CancellationToken cancellationToken = default);
    ValueTask SetAsync(string path, CancellationToken cancellationToken = default);
}

