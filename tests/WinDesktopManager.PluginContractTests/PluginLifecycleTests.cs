using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinDesktopManager.Kernel;
using WinDesktopManager.Plugin.Abstractions;
using WinDesktopManager.Plugin.Runtime;

namespace WinDesktopManager.PluginContractTests;

[TestClass]
public sealed class PluginLifecycleTests
{
    [TestMethod]
    public async Task BuiltInPluginActivationAndDeactivationRemoveContributions()
    {
        var cards = new CardRegistry();
        var manager = CreateManager(cards);
        manager.RegisterBuiltIn(Manifest("valid"), () => new ValidPlugin());

        var activated = await manager.ActivateAsync("test.valid");
        Assert.IsTrue(activated.Succeeded);
        Assert.HasCount(1, cards.GetAll());

        var deactivated = await manager.DeactivateAsync("test.valid");
        Assert.IsTrue(deactivated.Succeeded);
        Assert.IsEmpty(cards.GetAll());
        Assert.AreEqual(PluginState.Disabled, manager.Plugins.Single().State);
    }

    [TestMethod]
    public async Task ThrowingPluginIsFaultedWithoutLeakingContributions()
    {
        var cards = new CardRegistry();
        var manager = CreateManager(cards);
        manager.RegisterBuiltIn(Manifest("throws"), () => new ThrowingPlugin());

        var result = await manager.ActivateAsync("test.throws");

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(PluginState.Faulted, result.State);
        Assert.IsEmpty(cards.GetAll());
    }

    [TestMethod]
    public void ManifestValidatorRejectsUnknownCapability()
    {
        var manifest = Manifest("bad") with { Capabilities = ["root-access"] };
        var error = new ManifestValidator().Validate(manifest, string.Empty, builtIn: true);
        Assert.IsNotNull(error);
    }

    private static PluginManager CreateManager(CardRegistry cards)
    {
        var commands = new CommandRegistry();
        var platform = new FakePlatform();
        return new PluginManager(id => new PluginExecutionScope(id, new NullLogger(), new InMemoryPluginSettings(id),
            cards, commands, new PluginScheduler(), new PluginEventBus(), platform));
    }

    private static PluginManifest Manifest(string id) => new($"test.{id}", id, "0.1.0", "0.1",
        "test.dll", typeof(ValidPlugin).FullName!, "0.1.0", ["cards"], ["card"]);

    private sealed class ValidPlugin : IPlugin, ICardProvider
    {
        public CardDescriptor Descriptor { get; } = new("test.card", "Test", "Test", "test", CardTemplateKind.Text,
            CardSize.Small, [CardSize.Small], TimeSpan.FromMinutes(1));
        public ValueTask ActivateAsync(IPluginContext context, CancellationToken token) { context.Cards.Register(this); return ValueTask.CompletedTask; }
        public ValueTask DeactivateAsync(CancellationToken token) => ValueTask.CompletedTask;
        public ValueTask InitializeAsync(CancellationToken token) => ValueTask.CompletedTask;
        public ValueTask<CardSnapshot> GetSnapshotAsync(CancellationToken token) => ValueTask.FromResult(new CardSnapshot(DateTimeOffset.Now, []));
        public ValueTask HandleActionAsync(CardAction action, CancellationToken token) => ValueTask.CompletedTask;
    }

    private sealed class ThrowingPlugin : IPlugin
    {
        public ValueTask ActivateAsync(IPluginContext context, CancellationToken token) => throw new InvalidOperationException("boom");
        public ValueTask DeactivateAsync(CancellationToken token) => ValueTask.CompletedTask;
    }

    private sealed class NullLogger : IPluginLogger { public void Log(PluginLogLevel level, string message, Exception? exception = null) { } }
    private sealed class FakePlatform : IPluginPlatform
    {
        public IShortcutPlatform Shortcuts { get; } = new FakeShortcuts();
        public IWallpaperPlatform Wallpapers { get; } = new FakeWallpapers();
        private sealed class FakeShortcuts : IShortcutPlatform { public ValueTask LaunchAsync(string target, CancellationToken token = default) => ValueTask.CompletedTask; }
        private sealed class FakeWallpapers : IWallpaperPlatform
        {
            public ValueTask<string?> GetCurrentAsync(CancellationToken token = default) => ValueTask.FromResult<string?>(null);
            public ValueTask SetAsync(string path, CancellationToken token = default) => ValueTask.CompletedTask;
        }
    }
}
