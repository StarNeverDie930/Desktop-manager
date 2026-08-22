using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Plugin.Shortcuts;

public sealed class ShortcutsPlugin : IPlugin, ICardProvider
{
    private IPluginContext? _context;
    public CardDescriptor Descriptor { get; } = new(
        "shortcuts.main", "快捷启动", "启动常用应用或位置", "apps",
        CardTemplateKind.Stack, CardSize.Wide, [CardSize.Small, CardSize.Wide, CardSize.Large], TimeSpan.FromMinutes(5));

    public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _context = context;
        context.Cards.Register(this);
        return ValueTask.CompletedTask;
    }
    public ValueTask DeactivateAsync(CancellationToken cancellationToken) { _context = null; return ValueTask.CompletedTask; }
    public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    public ValueTask<CardSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        CardElement[] elements =
        [
            new CardText("ShortcutsTitle", "常用位置", "Title"),
            new CardButton("OpenExplorer", "打开文件资源管理器", "open-explorer")
        ];
        return ValueTask.FromResult(new CardSnapshot(DateTimeOffset.Now, elements));
    }
    public async ValueTask HandleActionAsync(CardAction action, CancellationToken cancellationToken)
    {
        if (action.ActionId == "open-explorer" && _context is not null)
            await _context.Platform.Shortcuts.LaunchAsync("explorer.exe", cancellationToken);
    }
}

