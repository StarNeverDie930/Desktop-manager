using System.Collections.Concurrent;
using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Kernel;

public sealed class PluginExecutionScope : IPluginContext, IAsyncDisposable
{
    private readonly List<IAsyncDisposable> _contributions = [];
    private readonly object _gate = new();

    public PluginExecutionScope(string pluginId, IPluginLogger logger, IPluginSettings settings,
        ICardRegistry cards, ICommandRegistry commands, IPluginScheduler scheduler,
        IPluginEventBus events, IPluginPlatform platform)
    {
        PluginId = pluginId;
        Logger = logger;
        Settings = settings;
        Cards = new TrackingCardRegistry(cards, Track);
        Commands = new TrackingCommandRegistry(commands, Track);
        Scheduler = new TrackingScheduler(scheduler, Track);
        Events = new TrackingEventBus(events, Track);
        Platform = platform;
    }

    public string PluginId { get; }
    public IPluginLogger Logger { get; }
    public IPluginSettings Settings { get; }
    public ICardRegistry Cards { get; }
    public ICommandRegistry Commands { get; }
    public IPluginScheduler Scheduler { get; }
    public IPluginEventBus Events { get; }
    public IPluginPlatform Platform { get; }

    private T Track<T>(T contribution) where T : IPluginContribution
    {
        lock (_gate) _contributions.Add(contribution);
        return contribution;
    }

    public async ValueTask DisposeAsync()
    {
        IAsyncDisposable[] contributions;
        lock (_gate)
        {
            contributions = [.. _contributions.AsEnumerable().Reverse()];
            _contributions.Clear();
        }
        foreach (var contribution in contributions)
            await contribution.DisposeAsync().ConfigureAwait(false);
    }

    private sealed class TrackingCardRegistry(ICardRegistry inner, Func<IPluginContribution, IPluginContribution> track) : ICardRegistry
    {
        public IPluginContribution Register(ICardProvider provider) => track(inner.Register(provider));
        public IReadOnlyList<ICardProvider> GetAll() => inner.GetAll();
    }

    private sealed class TrackingCommandRegistry(ICommandRegistry inner, Func<IPluginContribution, IPluginContribution> track) : ICommandRegistry
    {
        public IPluginContribution Register(ICommandProvider provider) => track(inner.Register(provider));
        public IReadOnlyList<ICommandProvider> GetAll() => inner.GetAll();
    }

    private sealed class TrackingScheduler(IPluginScheduler inner, Func<IPluginContribution, IPluginContribution> track) : IPluginScheduler
    {
        public IPluginContribution SchedulePeriodic(string jobId, TimeSpan interval, Func<CancellationToken, ValueTask> callback)
            => track(inner.SchedulePeriodic(jobId, interval, callback));
    }

    private sealed class TrackingEventBus(IPluginEventBus inner, Func<IPluginContribution, IPluginContribution> track) : IPluginEventBus
    {
        public ValueTask PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : notnull
            => inner.PublishAsync(message, cancellationToken);
        public IPluginContribution Subscribe<T>(Func<T, CancellationToken, ValueTask> handler) where T : notnull
            => track(inner.Subscribe(handler));
    }
}

public sealed class InMemoryPluginSettings(string pluginId) : IPluginSettings
{
    private static readonly ConcurrentDictionary<string, string?> Values = new(StringComparer.OrdinalIgnoreCase);
    public ValueTask<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        Values.TryGetValue($"{pluginId}:{key}", out var value);
        return ValueTask.FromResult(value);
    }
    public ValueTask SetAsync(string key, string? value, CancellationToken cancellationToken = default)
    {
        Values[$"{pluginId}:{key}"] = value;
        return ValueTask.CompletedTask;
    }
}

public sealed class PluginEventBus : IPluginEventBus
{
    private readonly ConcurrentDictionary<Type, ConcurrentDictionary<Guid, Delegate>> _handlers = new();
    public async ValueTask PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : notnull
    {
        if (!_handlers.TryGetValue(typeof(T), out var handlers)) return;
        foreach (var handler in handlers.Values.Cast<Func<T, CancellationToken, ValueTask>>())
            await handler(message, cancellationToken).ConfigureAwait(false);
    }
    public IPluginContribution Subscribe<T>(Func<T, CancellationToken, ValueTask> handler) where T : notnull
    {
        var id = Guid.NewGuid();
        var handlers = _handlers.GetOrAdd(typeof(T), _ => new());
        handlers[id] = handler;
        return new Contribution(() => handlers.TryRemove(id, out _));
    }
}

public sealed class PluginScheduler : IPluginScheduler
{
    public IPluginContribution SchedulePeriodic(string jobId, TimeSpan interval, Func<CancellationToken, ValueTask> callback)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        var cancellation = new CancellationTokenSource();
        _ = RunAsync(interval, callback, cancellation.Token);
        return new AsyncContribution(cancellation);
    }
    private static async Task RunAsync(TimeSpan interval, Func<CancellationToken, ValueTask> callback, CancellationToken token)
    {
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                await callback(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
    private sealed class AsyncContribution(CancellationTokenSource source) : IPluginContribution
    {
        public ValueTask DisposeAsync()
        {
            source.Cancel();
            source.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
