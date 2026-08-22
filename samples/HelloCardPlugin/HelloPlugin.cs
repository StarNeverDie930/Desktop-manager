using WinDesktopManager.Plugin.Abstractions;

namespace HelloCardPlugin;

public sealed class HelloPlugin : IPlugin, ICardProvider
{
    public CardDescriptor Descriptor { get; } = new("hello.card", "Hello", "最小插件示例", "hello",
        CardTemplateKind.Text, CardSize.Small, [CardSize.Small], TimeSpan.FromMinutes(1));
    public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellationToken) { context.Cards.Register(this); return ValueTask.CompletedTask; }
    public ValueTask DeactivateAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    public ValueTask<CardSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        => ValueTask.FromResult(new CardSnapshot(DateTimeOffset.Now, [new CardText("HelloText", "Hello, WinDesktopManager!")]));
    public ValueTask HandleActionAsync(CardAction action, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
