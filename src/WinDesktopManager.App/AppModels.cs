using CommunityToolkit.Mvvm.ComponentModel;
using WinDesktopManager.Kernel;
using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.App;

public sealed partial class CardViewModel(CardInstance instance, ICardProvider provider) : ObservableObject
{
    public CardInstance Instance { get; set; } = instance;
    public ICardProvider Provider { get; } = provider;
    [ObservableProperty] public partial CardSnapshot? Snapshot { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
}

