using System.Reflection;
using System.Runtime.CompilerServices;
using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Plugin.Runtime;

public sealed class PluginManager(
    Func<string, IPluginContext> contextFactory,
    ManifestValidator? validator = null)
{
    private readonly ManifestValidator _validator = validator ?? new();
    private readonly Dictionary<string, PluginHandle> _plugins = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler<PluginDescriptor>? PluginChanged;

    public IReadOnlyList<PluginDescriptor> Plugins
        => [.. _plugins.Values.Select(handle => handle.Descriptor).OrderBy(plugin => plugin.Manifest.Name)];

    public PluginDescriptor RegisterBuiltIn(PluginManifest manifest, Func<IPlugin> factory)
    {
        var error = _validator.Validate(manifest, string.Empty, builtIn: true);
        if (error is not null) throw new InvalidOperationException(error);
        EnsureUnique(manifest.Id);
        var handle = new PluginHandle(new PluginDescriptor(manifest, string.Empty, PluginState.Disabled, IsBuiltIn: true), factory);
        _plugins.Add(manifest.Id, handle);
        return handle.Descriptor;
    }

    public async ValueTask<IReadOnlyList<PluginDescriptor>> DiscoverExternalAsync(
        string rootPath, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(rootPath)) return [];
        var discovered = new List<PluginDescriptor>();
        foreach (var manifestPath in Directory.EnumerateFiles(rootPath, "plugin.json", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (manifest, error) = await _validator.ReadAsync(manifestPath, cancellationToken);
            if (manifest is null) continue;
            if (_plugins.ContainsKey(manifest.Id)) continue;
            var state = error is null ? PluginState.Disabled : PluginState.Incompatible;
            var descriptor = new PluginDescriptor(manifest, Path.GetDirectoryName(manifestPath)!, state, error);
            _plugins.Add(manifest.Id, new PluginHandle(descriptor));
            discovered.Add(descriptor);
        }
        return discovered;
    }

    public async ValueTask<PluginActivationResult> ActivateAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        var handle = Get(pluginId);
        if (handle.Descriptor.State == PluginState.Active)
            return new(true, PluginState.Active);
        if (handle.Descriptor.State == PluginState.Incompatible)
            return new(false, PluginState.Incompatible, handle.Descriptor.Error);

        SetState(handle, PluginState.Activating);
        try
        {
            handle.Context = contextFactory(pluginId);
            handle.Instance = handle.BuiltInFactory?.Invoke() ?? LoadExternal(handle);
            await handle.Instance.ActivateAsync(handle.Context, cancellationToken).ConfigureAwait(false);
            SetState(handle, PluginState.Active);
            return new(true, PluginState.Active);
        }
        catch (Exception exception)
        {
            if (handle.Context is IAsyncDisposable disposable) await disposable.DisposeAsync().ConfigureAwait(false);
            handle.Context = null;
            handle.Instance = null;
            SetState(handle, PluginState.Faulted, exception.Message);
            return new(false, PluginState.Faulted, exception.Message);
        }
    }

    public async ValueTask<PluginActivationResult> DeactivateAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        var handle = Get(pluginId);
        if (handle.Descriptor.State is PluginState.Disabled or PluginState.Discovered)
            return new(true, PluginState.Disabled);

        SetState(handle, PluginState.Deactivating);
        if (handle.Context is IAsyncDisposable scope)
            await scope.DisposeAsync().ConfigureAwait(false);

        string? error = null;
        if (handle.Instance is not null)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try { await handle.Instance.DeactivateAsync(timeout.Token).ConfigureAwait(false); }
            catch (Exception exception) { error = exception.Message; }
        }

        handle.Instance = null;
        handle.Context = null;
        var unloaded = ReleaseLoadContext(handle);
        var finalState = unloaded ? PluginState.Disabled : PluginState.RestartRequired;
        SetState(handle, finalState, error ?? (unloaded ? null : "Plugin assembly is still referenced; restart is required."));
        return new(error is null, finalState, handle.Descriptor.Error);
    }

    private static IPlugin LoadExternal(PluginHandle handle)
    {
        var assemblyPath = Path.GetFullPath(Path.Combine(handle.Descriptor.RootPath, handle.Descriptor.Manifest.EntryAssembly));
        var loadContext = new PluginLoadContext(assemblyPath);
        handle.LoadContext = loadContext;
        var assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
        var type = assembly.GetType(handle.Descriptor.Manifest.EntryType, throwOnError: true)!;
        if (!typeof(IPlugin).IsAssignableFrom(type))
            throw new InvalidOperationException($"Entry type '{type.FullName}' does not implement IPlugin.");
        return (IPlugin)(Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"Could not create '{type.FullName}'."));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ReleaseLoadContext(PluginHandle handle)
    {
        if (handle.LoadContext is null) return true;
        var weakReference = new WeakReference(handle.LoadContext, trackResurrection: true);
        handle.LoadContext.Unload();
        handle.LoadContext = null;
        for (var attempt = 0; weakReference.IsAlive && attempt < 5; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return !weakReference.IsAlive;
    }

    private PluginHandle Get(string pluginId)
        => _plugins.TryGetValue(pluginId, out var handle) ? handle : throw new KeyNotFoundException(pluginId);

    private void EnsureUnique(string pluginId)
    {
        if (_plugins.ContainsKey(pluginId)) throw new InvalidOperationException($"Plugin '{pluginId}' is already registered.");
    }

    private void SetState(PluginHandle handle, PluginState state, string? error = null)
    {
        handle.Descriptor = handle.Descriptor with { State = state, Error = error };
        PluginChanged?.Invoke(this, handle.Descriptor);
    }

    private sealed class PluginHandle(PluginDescriptor descriptor, Func<IPlugin>? builtInFactory = null)
    {
        public PluginDescriptor Descriptor { get; set; } = descriptor;
        public Func<IPlugin>? BuiltInFactory { get; } = builtInFactory;
        public PluginLoadContext? LoadContext { get; set; }
        public IPlugin? Instance { get; set; }
        public IPluginContext? Context { get; set; }
    }
}
