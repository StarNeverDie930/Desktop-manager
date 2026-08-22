using System.Collections.Concurrent;
using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Kernel;

public sealed class CardRegistry : ICardRegistry
{
    private readonly ConcurrentDictionary<string, ICardProvider> _providers = new(StringComparer.OrdinalIgnoreCase);

    public IPluginContribution Register(ICardProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (!_providers.TryAdd(provider.Descriptor.Id, provider))
            throw new InvalidOperationException($"Card '{provider.Descriptor.Id}' is already registered.");
        return new Contribution(() => _providers.TryRemove(provider.Descriptor.Id, out _));
    }

    public IReadOnlyList<ICardProvider> GetAll() => [.. _providers.Values.OrderBy(p => p.Descriptor.DisplayName)];
}

public sealed class CommandRegistry : ICommandRegistry
{
    private readonly ConcurrentDictionary<string, ICommandProvider> _providers = new(StringComparer.OrdinalIgnoreCase);

    public IPluginContribution Register(ICommandProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (!_providers.TryAdd(provider.Id, provider))
            throw new InvalidOperationException($"Command '{provider.Id}' is already registered.");
        return new Contribution(() => _providers.TryRemove(provider.Id, out _));
    }

    public IReadOnlyList<ICommandProvider> GetAll() => [.. _providers.Values.OrderBy(p => p.DisplayName)];
}

internal sealed class Contribution(Action dispose) : IPluginContribution
{
    private Action? _dispose = dispose;
    public ValueTask DisposeAsync()
    {
        Interlocked.Exchange(ref _dispose, null)?.Invoke();
        return ValueTask.CompletedTask;
    }
}

public sealed class IconRegistry
{
    private readonly ConcurrentDictionary<string, string> _icons = new(StringComparer.OrdinalIgnoreCase);
    public bool Register(string key, string source) => _icons.TryAdd(key, source);
    public bool TryGet(string key, out string? source) => _icons.TryGetValue(key, out source);
}

