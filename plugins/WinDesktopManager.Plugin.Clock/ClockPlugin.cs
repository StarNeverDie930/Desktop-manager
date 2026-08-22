using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Plugin.Clock;

public sealed class ClockPlugin : IPlugin, ICardProvider
{
    public CardDescriptor Descriptor { get; } = new(
        "clock.main", "时间与日期", "显示当前本地时间", "clock",
        CardTemplateKind.Stack, CardSize.Wide, [CardSize.Small, CardSize.Wide], TimeSpan.FromSeconds(1));

    public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        context.Cards.Register(this);
        return ValueTask.CompletedTask;
    }
    public ValueTask DeactivateAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    public ValueTask<CardSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.Now;
        CardElement[] elements =
        [
            new CardText("ClockTime", now.ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture), "Display"),
            new CardText("ClockDate", now.ToString("yyyy年M月d日 dddd", System.Globalization.CultureInfo.CurrentCulture), "Caption")
        ];
        return ValueTask.FromResult(new CardSnapshot(now, elements));
    }
    public ValueTask HandleActionAsync(CardAction action, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
