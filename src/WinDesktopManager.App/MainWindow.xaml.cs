using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using WinDesktopManager.Kernel;
using WinDesktopManager.Platform.Windows;
using WinDesktopManager.Plugin.Abstractions;
using WinDesktopManager.Plugin.Clock;
using WinDesktopManager.Plugin.Runtime;
using WinDesktopManager.Plugin.Shortcuts;
using WinDesktopManager.Plugin.Wallpaper;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;

namespace WinDesktopManager.App;

public sealed partial class MainWindow : Window, IDisposable
{
    private enum ShellView { Main, Edit }
    private readonly PluginManager _plugins;
    private readonly CardRegistry _cards;
    private readonly SqliteStateStore _store;
    private readonly IHotkeyService _hotkeys;
    private readonly Dictionary<string, string> _providerPluginIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<CardViewModel> _cardInstances = [];
    private readonly FloatingCardHost _floatingCards = new();
    private AppWindow? _appWindow;
    private bool _isExiting;
    private TaskbarIcon? _taskbarIcon;
    private CardSurfaceStyle _cardSurfaceStyle = CardSurfaceStyle.Acrylic;
    private CancellationTokenSource? _slideCancellation;
    private bool _isDashboardVisible = true;
    private ShellView _activeView = ShellView.Main;
    private SettingsWindow? _settingsWindow;
    private PluginManagerWindow? _pluginManagerWindow;

    public MainWindow(PluginManager plugins, CardRegistry cards,
        SqliteStateStore store, IHotkeyService hotkeys)
    {
        InitializeComponent();
        _plugins = plugins;
        _cards = cards;
        _store = store;
        _hotkeys = hotkeys;
        RootGrid.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(RootGrid_KeyDown), true);
        SystemBackdrop = new DesktopAcrylicBackdrop();
        var windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(windowHandle);
        _appWindow = AppWindow.GetFromWindowId(windowId);
        PositionOnCursorDisplay();
        _appWindow.Closing += AppWindow_Closing;
        _floatingCards.ResizeRequested += async (_, card) => await ResizeCardAsync(card);
        _floatingCards.RemoveRequested += async (_, card) => await RemoveCardAsync(card);
    }

    public async ValueTask InitializeAsync()
    {
        RuntimeTrace.Write("Initialize begin");
        await WaitForVisualTreeAsync();
        ConfigureFlyoutWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        await _store.InitializeAsync();
        _cardSurfaceStyle = Enum.TryParse<CardSurfaceStyle>(await _store.GetSettingAsync("card.surface"), true, out var savedStyle)
            ? savedStyle
            : CardSurfaceStyle.Acrylic;
        _floatingCards.SetSurfaceStyle(_cardSurfaceStyle);
        var windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        _hotkeys.Attach(windowHandle);
        _hotkeys.Activated += (_, _) => DispatcherQueue.TryEnqueue(ToggleDashboard);
        CreateTaskbarIcon();

        RegisterBuiltInPlugins();
        var developmentRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinDesktopManager", "Plugins", "Dev");
        await _plugins.DiscoverExternalAsync(developmentRoot);
        foreach (var plugin in _plugins.Plugins.Where(plugin => plugin.State != PluginState.Incompatible))
        {
            var enabled = await _store.GetPluginEnabledAsync(plugin.Manifest.Id) ?? plugin.IsBuiltIn;
            if (enabled) await ActivatePluginAsync(plugin.Manifest.Id);
        }

        var savedHotkey = string.Equals(Environment.GetEnvironmentVariable("WDM_TEST_HOTKEY"), "1", StringComparison.Ordinal)
            ? new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x4B)
            : await _store.GetHotkeyAsync();
        if (savedHotkey is not null)
        {
            var result = _hotkeys.Register(savedHotkey);
            System.Diagnostics.Debug.WriteLine($"Hotkey registration: success={result.Succeeded}, error={result.Error}");
            if (!result.Succeeded) ShowStatus("快捷键未注册", result.Error, InfoBarSeverity.Warning);
        }

        await LoadLayoutAsync();
        RuntimeTrace.Write($"Initialize layout loaded: {_cardInstances.Count} cards");
        PositionOnCursorDisplay();
        await RefreshAllAsync();
        RuntimeTrace.Write("Initialize snapshots refreshed");
        RenderCards();
        RuntimeTrace.Write("Initialize cards rendered");

        if (await _store.GetSettingAsync("onboarding.complete") != "1")
        {
            await Task.Delay(750);
            await OpenSettingsAsync();
            await _store.SetSettingAsync("onboarding.complete", "1");
        }
    }

    private Task WaitForVisualTreeAsync()
    {
        if (RootGrid.XamlRoot is not null)
        {
            return Task.CompletedTask;
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        RoutedEventHandler? handler = null;
        handler = (_, _) =>
        {
            RootGrid.Loaded -= handler;
            completion.TrySetResult();
        };
        RootGrid.Loaded += handler;
        return completion.Task;
    }

    public void ShowDashboard() => _ = ShowDashboardAsync();

    private async Task ShowDashboardAsync()
    {
        _slideCancellation?.Cancel();
        _slideCancellation = new CancellationTokenSource();
        var token = _slideCancellation.Token;
        var workArea = GetActiveWorkArea();
        var target = GetTargetBounds();
        var hidden = new RectInt32(workArea.X + workArea.Width + 8, target.Y, target.Width, target.Height);
        _appWindow?.MoveAndResize(hidden);
        _appWindow?.Show();
        _isDashboardVisible = true;
        Activate();
        _ = RefreshAndRenderAsync();
        var cardsTask = _floatingCards.ShowAnimatedAsync(workArea, token);
        try
        {
            for (var step = 1; step <= 10; step++)
            {
                token.ThrowIfCancellationRequested();
                var progress = 1 - Math.Pow(1 - step / 10d, 3);
                var x = hidden.X + (int)((target.X - hidden.X) * progress);
                _appWindow?.MoveAndResize(new RectInt32(x, target.Y, target.Width, target.Height));
                await Task.Delay(12, token);
            }
            await cardsTask;
            _appWindow?.MoveAndResize(target);
        }
        catch (OperationCanceledException) { }
    }

    public void ShowInitializationError(Exception exception)
    {
        ShowStatus("初始化失败", exception.ToString(), InfoBarSeverity.Error);
        _appWindow?.Show();
        Activate();
    }

    private void ToggleDashboard()
    {
        if (_isDashboardVisible) HideDashboard(); else ShowDashboard();
    }

    private void CreateTaskbarIcon()
    {
        if (_taskbarIcon is not null) return;
        var menu = new MenuFlyout();
        var open = new MenuFlyoutItem { Text = "打开卡片", Command = new RelayCommand(() => RunOnUi(ShowDashboard)) };
        var settings = new MenuFlyoutItem { Text = "设置", Command = new RelayCommand(() => RunOnUi(OpenSettingsAsync)) };
        var plugins = new MenuFlyoutItem { Text = "插件", Command = new RelayCommand(() => RunOnUi(OpenPluginsAsync)) };
        var exit = new MenuFlyoutItem { Text = "退出", Command = new RelayCommand(() => RunOnUi(ExitApplication)) };
        menu.Items.Add(open);
        menu.Items.Add(settings);
        menu.Items.Add(plugins);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(exit);

        _taskbarIcon = new TaskbarIcon
        {
            ToolTipText = "WinDesktopManager",
            IconSource = new BitmapImage(new Uri("ms-appx:///Assets/app.ico")),
            NoLeftClickDelay = true,
            LeftClickCommand = new RelayCommand(() => RunOnUi(ToggleDashboard)),
            ContextFlyout = menu
        };
        _taskbarIcon.ForceCreate(false);
    }

    private void RunOnUi(Action action) => DispatcherQueue.TryEnqueue(() => action());

    private void RunOnUi(Func<Task> action) => DispatcherQueue.TryEnqueue(async () => await action());

    private async Task EnsureDashboardVisibleAsync()
    {
        if (!_isDashboardVisible) await ShowDashboardAsync();
        Activate();
    }

    private async Task OpenSettingsAsync()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Close();
            return;
        }
        _settingsWindow = new SettingsWindow(_cardSurfaceStyle, _hotkeys.Current, SaveSettingsWindowAsync, ClearHotkeyAsync);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Activate();
        await Task.CompletedTask;
    }

    private async Task OpenPluginsAsync()
    {
        if (_pluginManagerWindow is not null)
        {
            _pluginManagerWindow.Close();
            return;
        }
        _pluginManagerWindow = new PluginManagerWindow(_plugins, SetPluginEnabledFromWindowAsync);
        _pluginManagerWindow.Closed += (_, _) => _pluginManagerWindow = null;
        _pluginManagerWindow.Activate();
        await Task.CompletedTask;
    }

    private async Task<string?> SaveSettingsWindowAsync(CardSurfaceStyle style, HotkeyGesture? gesture)
    {
        if (gesture is not null)
        {
            var result = _hotkeys.Register(gesture);
            if (!result.Succeeded) return result.Error ?? "快捷键不可用。";
            await _store.SetHotkeyAsync(gesture);
        }
        _cardSurfaceStyle = style;
        _floatingCards.SetSurfaceStyle(style);
        await _store.SetSettingAsync("card.surface", style.ToString());
        return null;
    }

    private async Task ClearHotkeyAsync()
    {
        _hotkeys.Clear();
        await _store.SetHotkeyAsync(null);
    }

    private async Task SetPluginEnabledFromWindowAsync(string pluginId, bool enabled)
    {
        if (enabled)
        {
            await ActivatePluginAsync(pluginId);
            await LoadMissingCardsForPluginAsync(pluginId);
        }
        else
        {
            await DeactivatePluginAsync(pluginId);
        }
        await RefreshAllAsync();
        RenderCards();
    }

    private void HideDashboard() => _ = HideDashboardAsync();

    private async Task HideDashboardAsync()
    {
        if (!_isDashboardVisible) return;
        await ReturnToMainViewAsync();
        _slideCancellation?.Cancel();
        _slideCancellation = new CancellationTokenSource();
        var token = _slideCancellation.Token;
        var workArea = GetActiveWorkArea();
        var start = GetTargetBounds();
        var hiddenX = workArea.X + workArea.Width + 8;
        _isDashboardVisible = false;
        var cardsTask = _floatingCards.HideAnimatedAsync(token);
        try
        {
            for (var step = 1; step <= 8; step++)
            {
                token.ThrowIfCancellationRequested();
                var x = start.X + (int)((hiddenX - start.X) * (step / 8d));
                _appWindow?.MoveAndResize(new RectInt32(x, start.Y, start.Width, start.Height));
                await Task.Delay(10, token);
            }
            await cardsTask;
        }
        catch (OperationCanceledException) { }
        _appWindow?.Hide();
        _appWindow?.MoveAndResize(start);
    }

    private Task ReturnToMainViewAsync()
    {
        if (_activeView == ShellView.Edit) SetEditMode(false);
        return Task.CompletedTask;
    }

    private void ConfigureFlyoutWindow(nint windowHandle)
    {
        ExtendsContentIntoTitleBar = true;
        FlyoutWindowStyle.ApplyVisualChrome(windowHandle);
        if (_appWindow?.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
    }

    private void RegisterBuiltInPlugins()
    {
        _plugins.RegisterBuiltIn(CreateManifest("clock", "时间与日期", typeof(ClockPlugin)), () => new ClockPlugin());
        _plugins.RegisterBuiltIn(CreateManifest("shortcuts", "快捷启动", typeof(ShortcutsPlugin), "shortcuts"), () => new ShortcutsPlugin());
        _plugins.RegisterBuiltIn(CreateManifest("wallpaper", "壁纸", typeof(WallpaperPlugin), "wallpaper"), () => new WallpaperPlugin());
    }

    private static PluginManifest CreateManifest(string id, string name, Type entryType, params string[] extraCapabilities)
        => new($"com.windesktopmanager.{id}", name, "0.1.0", "0.1", entryType.Assembly.GetName().Name + ".dll",
            entryType.FullName!, "0.1.0", ["cards", .. extraCapabilities], ["card"]);

    private async ValueTask ActivatePluginAsync(string pluginId)
    {
        var previousCards = _cards.GetAll().Select(card => card.Descriptor.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = await _plugins.ActivateAsync(pluginId);
        if (!result.Succeeded)
        {
            ShowStatus("插件启动失败", result.Error, InfoBarSeverity.Error);
            return;
        }
        foreach (var provider in _cards.GetAll().Where(provider => !previousCards.Contains(provider.Descriptor.Id)))
            _providerPluginIds[provider.Descriptor.Id] = pluginId;
        await _store.SetPluginEnabledAsync(pluginId, true);
    }

    private async ValueTask DeactivatePluginAsync(string pluginId)
    {
        var cardIds = _providerPluginIds.Where(pair => pair.Value == pluginId).Select(pair => pair.Key).ToHashSet();
        foreach (var card in _cardInstances.Where(card => cardIds.Contains(card.Instance.CardId)))
            card.Instance = card.Instance with { IsDormant = true };
        await _plugins.DeactivateAsync(pluginId);
        await _store.SetPluginEnabledAsync(pluginId, false);
        await SaveLayoutAsync();
        RenderCards();
    }

    private async ValueTask LoadLayoutAsync()
    {
        var saved = await _store.LoadAsync();
        foreach (var instance in saved)
        {
            var provider = _cards.GetAll().FirstOrDefault(card => card.Descriptor.Id == instance.CardId);
            if (provider is not null) _cardInstances.Add(new CardViewModel(instance with { IsDormant = false }, provider));
        }
        if (_cardInstances.Count != 0) return;
        var index = 0;
        foreach (var provider in _cards.GetAll())
        {
            var pluginId = _providerPluginIds.GetValueOrDefault(provider.Descriptor.Id, "unknown");
            var instance = new CardInstance(Guid.NewGuid(), pluginId, provider.Descriptor.Id,
                index % 2, index / 2, provider.Descriptor.DefaultSize);
            _cardInstances.Add(new CardViewModel(instance, provider));
            index++;
        }
        await SaveLayoutAsync();
    }

    private async ValueTask SaveLayoutAsync()
        => await _store.SaveAsync([.. _cardInstances.Select(card => card.Instance)]);

    private async Task RefreshAllAsync()
    {
        foreach (var card in _cardInstances.Where(card => !card.Instance.IsDormant))
        {
            card.IsBusy = true;
            try { card.Snapshot = await card.Provider.GetSnapshotAsync(CancellationToken.None); }
            catch (Exception exception) { card.Snapshot = new CardSnapshot(DateTimeOffset.Now, [], exception.Message); }
            finally { card.IsBusy = false; }
        }
    }

    private async Task RefreshAndRenderAsync()
    {
        await RefreshAllAsync();
        RenderCards();
    }

    private void RenderCards()
    {
        RuntimeTrace.Write($"RenderCards begin view={_activeView} cards={_cardInstances.Count}");
        var normalized = GridLayoutEngine.Normalize(
            _cardInstances.Where(card => !card.Instance.IsDormant).Select(card => card.Instance), 2);
        foreach (var instance in normalized)
            _cardInstances.First(card => card.Instance.InstanceId == instance.InstanceId).Instance = instance;
        _floatingCards.Sync(_cardInstances, GetActiveWorkArea());
        RuntimeTrace.Write("RenderCards end");
    }

    private Grid CreateCard(CardViewModel viewModel)
    {
        var content = new StackPanel { Spacing = 10 };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = viewModel.Provider.Descriptor.DisplayName, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var resize = new Button { Content = "调整", Tag = viewModel, Padding = new Thickness(8, 4, 8, 4) };
        resize.SetValue(AutomationProperties.AutomationIdProperty, $"ResizeCard_{viewModel.Instance.InstanceId}");
        resize.Click += ResizeCard_Click;
        var remove = new Button { Content = "删除", Tag = viewModel, Padding = new Thickness(8, 4, 8, 4) };
        remove.SetValue(AutomationProperties.AutomationIdProperty, $"RemoveCard_{viewModel.Instance.InstanceId}");
        remove.Click += RemoveCard_Click;
        actions.Children.Add(resize); actions.Children.Add(remove);
        Grid.SetColumn(actions, 1); header.Children.Add(actions); content.Children.Add(header);

        if (viewModel.Snapshot?.Error is { } error)
            content.Children.Add(new TextBlock { Text = error, Foreground = new SolidColorBrush(Colors.OrangeRed), TextWrapping = TextWrapping.Wrap });
        else if (viewModel.Snapshot is { } snapshot)
            foreach (var element in snapshot.Elements) content.Children.Add(RenderElement(element, viewModel.Provider));
        else content.Children.Add(new ProgressRing { IsActive = true });

        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 0),
            Child = content
        };
        var cardSurface = new Grid
        {
            CanDrag = true,
            AllowDrop = true,
            Tag = viewModel
        };
        cardSurface.Children.Add(border);
        cardSurface.SetValue(AutomationProperties.AutomationIdProperty, $"Card_{viewModel.Provider.Descriptor.Id}_{viewModel.Instance.InstanceId}");
        cardSurface.DragStarting += Card_DragStarting;
        cardSurface.Drop += Card_Drop;
        return cardSurface;
    }

    private FrameworkElement RenderElement(CardElement element, ICardProvider provider)
    {
        FrameworkElement control = element switch
        {
            CardText text => new TextBlock { Text = text.Text, FontSize = text.Style == "Display" ? 38 : text.Style == "Title" ? 20 : 14, TextWrapping = TextWrapping.Wrap },
            CardImage image => new Image { Source = CreateImageSource(image.Source), Stretch = Stretch.UniformToFill, MaxHeight = 220 },
            CardIcon icon => new FontIcon { Glyph = "\uE8B7", FontSize = 28 },
            CardProgress progress => new ProgressBar { Value = progress.Value, Maximum = 100 },
            CardKeyValue keyValue => CreateKeyValuePanel(keyValue.Values),
            CardButton button => CreateActionButton(button, provider),
            CardContainer container => CreateContainer(container, provider),
            _ => new TextBlock { Text = "不支持的卡片元素" }
        };
        control.SetValue(AutomationProperties.AutomationIdProperty, element.AutomationId);
        return control;
    }

    private static BitmapImage? CreateImageSource(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        try { return new BitmapImage(new Uri(source, UriKind.Absolute)); }
        catch (UriFormatException) { return null; }
    }

    private static StackPanel CreateKeyValuePanel(IReadOnlyDictionary<string, string> values)
    {
        var panel = new StackPanel { Spacing = 6 };
        foreach (var pair in values) panel.Children.Add(new TextBlock { Text = $"{pair.Key}  {pair.Value}" });
        return panel;
    }

    private static Button CreateActionButton(CardButton button, ICardProvider provider)
    {
        var control = new Button { Content = button.Label, Tag = (provider, button.ActionId) };
        control.Click += async (_, _) => await provider.HandleActionAsync(new CardAction(button.ActionId), CancellationToken.None);
        return control;
    }

    private StackPanel CreateContainer(CardContainer container, ICardProvider provider)
    {
        var panel = new StackPanel { Spacing = 8 };
        foreach (var child in container.Children) panel.Children.Add(RenderElement(child, provider));
        return panel;
    }

    private async void ResizeCard_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CardViewModel card) return;
        await ResizeCardAsync(card);
    }

    private async Task ResizeCardAsync(CardViewModel card)
    {
        var supported = card.Provider.Descriptor.SupportedSizes;
        var index = supported.IndexOf(card.Instance.Size);
        card.Instance = card.Instance with { Size = supported[(index + 1 + supported.Count) % supported.Count] };
        await SaveLayoutAsync(); RenderCards();
    }

    private async void RemoveCard_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CardViewModel card) return;
        await RemoveCardAsync(card);
    }

    private async Task RemoveCardAsync(CardViewModel card)
    {
        var pluginId = card.Instance.PluginId;
        _cardInstances.Remove(card);
        if (!_cardInstances.Any(instance =>
                !instance.Instance.IsDormant
                && string.Equals(instance.Instance.PluginId, pluginId, StringComparison.OrdinalIgnoreCase)))
        {
            await DeactivatePluginAsync(pluginId);
            return;
        }
        await SaveLayoutAsync();
        RenderCards();
    }

    private void Card_DragStarting(UIElement sender, DragStartingEventArgs args)
    {
        if ((sender as FrameworkElement)?.Tag is CardViewModel card)
        {
            args.Data.SetText(card.Instance.InstanceId.ToString());
            args.Data.RequestedOperation = DataPackageOperation.Move;
        }
    }

    private async void Card_Drop(object sender, DragEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CardViewModel target || !e.DataView.Contains(StandardDataFormats.Text)) return;
        var value = await e.DataView.GetTextAsync();
        if (!Guid.TryParse(value, out var sourceId)) return;
        var source = _cardInstances.FirstOrDefault(card => card.Instance.InstanceId == sourceId);
        if (source is null || ReferenceEquals(source, target)) return;
        (source.Instance, target.Instance) = (source.Instance with { Column = target.Instance.Column, Row = target.Instance.Row },
            target.Instance with { Column = source.Instance.Column, Row = source.Instance.Row });
        await SaveLayoutAsync(); RenderCards();
    }

    private void AddCardButton_Click(object sender, RoutedEventArgs e)
    {
        var flyout = new MenuFlyout();
        foreach (var provider in _cards.GetAll())
        {
            var item = new MenuFlyoutItem { Text = provider.Descriptor.DisplayName, Tag = provider };
            item.Click += async (_, _) =>
            {
                var pluginId = _providerPluginIds.GetValueOrDefault(provider.Descriptor.Id, "unknown");
                _cardInstances.Add(new CardViewModel(new CardInstance(Guid.NewGuid(), pluginId, provider.Descriptor.Id,
                    0, _cardInstances.Count, provider.Descriptor.DefaultSize), provider));
                await SaveLayoutAsync(); await RefreshAllAsync(); RenderCards();
            };
            flyout.Items.Add(item);
        }
        flyout.ShowAt((FrameworkElement)sender);
    }

    private async void SettingsButton_Click(object sender, RoutedEventArgs e) => await OpenSettingsAsync();
    private async void PluginsButton_Click(object sender, RoutedEventArgs e) => await OpenPluginsAsync();

    private void EditModeButton_Click(object sender, RoutedEventArgs e)
    {
        SetEditMode(EditModeButton.IsChecked == true);
    }

    private void SetEditMode(bool isEditing)
    {
        RuntimeTrace.Write($"SetEditMode begin editing={isEditing}");
        _activeView = isEditing ? ShellView.Edit : ShellView.Main;
        if (EditModeButton.IsChecked != isEditing) EditModeButton.IsChecked = isEditing;
        AddCardButton.Visibility = isEditing ? Visibility.Visible : Visibility.Collapsed;
        PositionOnCursorDisplay();
        _floatingCards.SetEditMode(isEditing);
        RuntimeTrace.Write("SetEditMode end");
    }

    private async ValueTask LoadMissingCardsForPluginAsync(string pluginId)
    {
        foreach (var provider in _cards.GetAll().Where(provider => _providerPluginIds.GetValueOrDefault(provider.Descriptor.Id) == pluginId))
        {
            var existing = _cardInstances.Where(card => card.Instance.CardId == provider.Descriptor.Id).ToList();
            foreach (var card in existing) card.Instance = card.Instance with { IsDormant = false };
            if (existing.Count == 0)
                _cardInstances.Add(new CardViewModel(new CardInstance(Guid.NewGuid(), pluginId, provider.Descriptor.Id, 0,
                    _cardInstances.Count, provider.Descriptor.DefaultSize), provider));
        }
        await SaveLayoutAsync();
    }

    private void PositionOnCursorDisplay() => _appWindow?.MoveAndResize(GetTargetBounds());

    private static RectInt32 GetActiveWorkArea()
    {
        if (!GetCursorPos(out var point))
        {
            point = new NativePoint();
        }

        var display = DisplayArea.GetFromPoint(new PointInt32(point.X, point.Y), DisplayAreaFallback.Primary);
        return display.WorkArea;
    }

    private RectInt32 GetTargetBounds()
    {
        var work = GetActiveWorkArea();
        var rightMargin = Math.Max(1, (int)Math.Round(work.Width * 0.009));
        var topMargin = Math.Max(1, (int)Math.Round(work.Height * 0.016));
        var buttonCount = _activeView == ShellView.Edit ? 4 : 3;
        var buttonUnit = work.Height * 0.075;
        var proportionalSpacing = work.Height * 0.012;
        var width = Math.Min(work.Width - (rightMargin * 2),
            Math.Max(1, (int)Math.Round((buttonCount * buttonUnit)
                + ((buttonCount - 1) * proportionalSpacing))));
        var height = Math.Min(work.Height - (topMargin * 2),
            Math.Max(1, (int)Math.Round(work.Height * 0.07)));

        return new RectInt32(work.X + work.Width - width - rightMargin, work.Y + topMargin, width, height);
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_isExiting) return;
        args.Cancel = true;
        HideDashboard();
    }

    private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Escape) return;
        e.Handled = true;
        if (_activeView == ShellView.Edit) SetEditMode(false);
        else HideDashboard();
    }

    private void ExitApplication()
    {
        _isExiting = true;
        Dispose();
        Close();
    }

    public void Dispose()
    {
        _slideCancellation?.Cancel();
        _slideCancellation?.Dispose();
        _hotkeys.Dispose();
        _settingsWindow?.Close();
        _settingsWindow = null;
        _pluginManagerWindow?.Close();
        _pluginManagerWindow = null;
        _taskbarIcon?.Dispose();
        _taskbarIcon = null;
        _floatingCards.Dispose();
        GC.SuppressFinalize(this);
    }

    private void ShowStatus(string title, string? message, InfoBarSeverity severity)
    {
        StatusInfoBar.Title = title; StatusInfoBar.Message = message ?? string.Empty;
        StatusInfoBar.Severity = severity; StatusInfoBar.IsOpen = true;
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X; public int Y; }
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetCursorPos(out NativePoint point);
}

internal static class ListExtensions
{
    public static int IndexOf<T>(this IReadOnlyList<T> items, T value)
    {
        for (var index = 0; index < items.Count; index++) if (EqualityComparer<T>.Default.Equals(items[index], value)) return index;
        return -1;
    }
}
