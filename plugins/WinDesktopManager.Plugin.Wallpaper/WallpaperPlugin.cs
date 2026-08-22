using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Plugin.Wallpaper;

public sealed class WallpaperPlugin : IPlugin, ICardProvider
{
    private IPluginContext? _context;
    public CardDescriptor Descriptor { get; } = new(
        "wallpaper.main", "壁纸", "查看并应用桌面壁纸", "wallpaper",
        CardTemplateKind.Image, CardSize.Large, [CardSize.Wide, CardSize.Large], TimeSpan.FromMinutes(1));

    public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _context = context;
        context.Cards.Register(this);
        return ValueTask.CompletedTask;
    }
    public ValueTask DeactivateAsync(CancellationToken cancellationToken) { _context = null; return ValueTask.CompletedTask; }
    public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    public async ValueTask<CardSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        var current = _context is null ? null : await _context.Platform.Wallpapers.GetCurrentAsync(cancellationToken);
        var elements = new List<CardElement> { new CardText("WallpaperTitle", "当前壁纸", "Title") };
        if (!string.IsNullOrWhiteSpace(current)) elements.Add(new CardImage("WallpaperPreview", current, "当前桌面壁纸"));
        else elements.Add(new CardText("WallpaperEmpty", "尚未获取到壁纸", "Caption"));
        return new CardSnapshot(DateTimeOffset.Now, elements);
    }
    public async ValueTask HandleActionAsync(CardAction action, CancellationToken cancellationToken)
    {
        if (action.ActionId == "apply" && _context is not null && action.Arguments?.TryGetValue("path", out var path) == true)
            await _context.Platform.Wallpapers.SetAsync(path, cancellationToken);
    }
}

