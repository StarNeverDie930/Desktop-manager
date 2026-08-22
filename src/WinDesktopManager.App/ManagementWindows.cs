using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WinDesktopManager.Platform.Windows;
using WinDesktopManager.Plugin.Abstractions;
using WinDesktopManager.Plugin.Runtime;
using Windows.Graphics;

namespace WinDesktopManager.App;

internal sealed partial class SettingsWindow : Window
{
    private readonly ComboBox _surface = new();
    private readonly TextBox _hotkeyRecorder = new()
    {
        IsReadOnly = true,
        PlaceholderText = "点击此处，然后按下快捷键组合"
    };
    private readonly InfoBar _status = new() { IsOpen = false, IsClosable = true };
    private readonly Func<CardSurfaceStyle, HotkeyGesture?, Task<string?>> _save;
    private readonly Func<Task> _clearHotkey;

    public SettingsWindow(CardSurfaceStyle style, HotkeyGesture? hotkey,
        Func<CardSurfaceStyle, HotkeyGesture?, Task<string?>> save,
        Func<Task> clearHotkey)
    {
        _save = save;
        _clearHotkey = clearHotkey;
        Title = "WinDesktopManager 设置";
        SystemBackdrop = new DesktopAcrylicBackdrop();
        ConfigureManagementWindow(this);

        _surface.ItemsSource = new[]
        {
            new SurfaceChoice("毛玻璃", CardSurfaceStyle.Acrylic),
            new SurfaceChoice("灰色", CardSurfaceStyle.Gray)
        };
        _surface.SelectedItem = _surface.Items.Cast<SurfaceChoice>().First(item => item.Style == style);
        _hotkeyRecorder.Text = hotkey is null ? string.Empty : FormatGesture(hotkey);
        _hotkeyRecorder.SetValue(AutomationProperties.AutomationIdProperty, "HotkeyRecorder");
        _hotkeyRecorder.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(HotkeyRecorder_KeyDown), true);
        _hotkeyRecorder.GotFocus += (_, _) => _hotkeyRecorder.SelectAll();

        var saveButton = new Button { Content = "保存", Style = Application.Current.Resources["AccentButtonStyle"] as Style };
        saveButton.Click += SaveButton_Click;
        var clearButton = new Button { Content = "清除快捷键" };
        clearButton.Click += ClearButton_Click;
        var closeButton = new Button { Content = "关闭" };
        closeButton.Click += (_, _) => Close();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        actions.Children.Add(closeButton);
        actions.Children.Add(clearButton);
        actions.Children.Add(saveButton);

        var content = new StackPanel { Spacing = 16 };
        content.Children.Add(new TextBlock { Text = "设置", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        content.Children.Add(new TextBlock { Text = "设置窗口独立运行，不会隐藏或重排桌面卡片。", Opacity = 0.72, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = "卡片背景", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        content.Children.Add(_surface);
        content.Children.Add(new TextBlock { Text = "唤起快捷键", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        content.Children.Add(_hotkeyRecorder);
        content.Children.Add(new TextBlock { Text = "点击录制框后直接按下组合键；检测成功后会自动保存。", Opacity = 0.64, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = "失焦自动收起暂时停用；托盘和自定义快捷键仍可正常使用。", Opacity = 0.64, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(_status);
        content.Children.Add(actions);

        Content = new ScrollViewer
        {
            Content = content,
            Padding = new Thickness(28),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        PositionWindow(this, 0.36, 0.66);
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_surface.SelectedItem is not SurfaceChoice surface) return;
        var error = await _save(surface.Style, null);
        if (error is not null) ShowError(error);
        else Close();
    }

    private async void HotkeyRecorder_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        e.Handled = true;
        var virtualKey = (uint)e.Key;
        if (virtualKey == 0x1B)
        {
            _status.Title = "已取消录制";
            _status.Message = "原快捷键保持不变。";
            _status.Severity = InfoBarSeverity.Informational;
            _status.IsOpen = true;
            return;
        }
        if (IsModifierKey(virtualKey))
        {
            _hotkeyRecorder.PlaceholderText = "继续按下一个非修饰键";
            return;
        }

        var modifiers = GetPressedModifiers();
        if (modifiers == HotkeyModifiers.None)
        {
            ShowError("快捷键必须包含 Win、Ctrl、Alt 或 Shift 中的至少一个修饰键。");
            return;
        }

        if (_surface.SelectedItem is not SurfaceChoice surface) return;
        var gesture = new HotkeyGesture(modifiers, virtualKey);
        _hotkeyRecorder.Text = FormatGesture(gesture);
        var error = await _save(surface.Style, gesture);
        if (error is not null)
        {
            ShowError(error);
            return;
        }

        _status.Title = "快捷键已自动保存";
        _status.Message = _hotkeyRecorder.Text;
        _status.Severity = InfoBarSeverity.Success;
        _status.IsOpen = true;
    }

    private async void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        await _clearHotkey();
        _hotkeyRecorder.Text = string.Empty;
        _status.Title = "快捷键已清除";
        _status.Message = "仍可通过托盘图标打开应用。";
        _status.Severity = InfoBarSeverity.Success;
        _status.IsOpen = true;
    }

    private void ShowError(string message)
    {
        _status.Title = "无法保存";
        _status.Message = message;
        _status.Severity = InfoBarSeverity.Warning;
        _status.IsOpen = true;
    }

    private static HotkeyModifiers GetPressedModifiers()
    {
        var modifiers = HotkeyModifiers.None;
        if (IsKeyDown(0x5B) || IsKeyDown(0x5C)) modifiers |= HotkeyModifiers.Win;
        if (IsKeyDown(0x11)) modifiers |= HotkeyModifiers.Control;
        if (IsKeyDown(0x12)) modifiers |= HotkeyModifiers.Alt;
        if (IsKeyDown(0x10)) modifiers |= HotkeyModifiers.Shift;
        return modifiers;
    }

    private static bool IsModifierKey(uint virtualKey)
        => virtualKey is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    private static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static string FormatGesture(HotkeyGesture gesture)
    {
        var parts = new List<string>();
        if (gesture.Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        if (gesture.Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (gesture.Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (gesture.Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        parts.Add(FormatKey(gesture.VirtualKey));
        return string.Join(" + ", parts);
    }

    private static string FormatKey(uint virtualKey)
    {
        if (virtualKey is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A) return ((char)virtualKey).ToString();
        if (virtualKey is >= 0x70 and <= 0x7B) return $"F{virtualKey - 0x6F}";
        return ((Windows.System.VirtualKey)virtualKey).ToString();
    }

    private sealed record SurfaceChoice(string Name, CardSurfaceStyle Style)
    {
        public override string ToString() => Name;
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int virtualKey);

    internal static void PositionWindow(Window window, double widthRatio, double heightRatio)
    {
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(handle));
        var work = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Max(1, (int)Math.Round(work.Width * widthRatio));
        var height = Math.Max(1, (int)Math.Round(work.Height * heightRatio));
        appWindow.MoveAndResize(new RectInt32(
            work.X + ((work.Width - width) / 2),
            work.Y + ((work.Height - height) / 2),
            width,
            height));
    }

    internal static void ConfigureManagementWindow(Window window)
    {
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(handle));
        window.ExtendsContentIntoTitleBar = true;
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;
        }
        FlyoutWindowStyle.Apply(handle);
        FlyoutWindowStyle.ApplyVisualChrome(handle);
    }
}

internal sealed class PluginManagerWindow : Window
{
    private readonly PluginManager _plugins;
    private readonly Func<string, bool, Task> _setEnabled;
    private readonly StackPanel _list = new() { Spacing = 10 };
    private readonly TextBlock _summary = new() { Opacity = 0.72 };
    private bool _refreshing;

    public PluginManagerWindow(PluginManager plugins, Func<string, bool, Task> setEnabled)
    {
        _plugins = plugins;
        _setEnabled = setEnabled;
        Title = "WinDesktopManager 插件";
        SystemBackdrop = new DesktopAcrylicBackdrop();
        SettingsWindow.ConfigureManagementWindow(this);
        var close = new Button { Content = "关闭", HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        var content = new StackPanel { Spacing = 16 };
        content.Children.Add(new TextBlock { Text = "插件管理", FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        content.Children.Add(_summary);
        content.Children.Add(_list);
        content.Children.Add(close);
        Content = new ScrollViewer
        {
            Content = content,
            Padding = new Thickness(28),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        RefreshList();
        PositionWindow(this, 0.42, 0.72);
    }

    private void RefreshList()
    {
        _refreshing = true;
        _list.Children.Clear();
        var plugins = _plugins.Plugins;
        var active = plugins.Count(plugin => plugin.State == PluginState.Active);
        _summary.Text = $"共 {plugins.Count} 个插件 · 已开启 {active} 个 · 已关闭 {plugins.Count - active} 个";
        foreach (var plugin in plugins)
        {
            var details = new StackPanel { Spacing = 3 };
            details.Children.Add(new TextBlock { Text = plugin.Manifest.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            details.Children.Add(new TextBlock { Text = $"{plugin.Manifest.Version} · {plugin.State}", Opacity = 0.7 });
            details.Children.Add(new TextBlock { Text = $"能力：{string.Join("、", plugin.Manifest.Capabilities)}", Opacity = 0.58, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(plugin.Error))
                details.Children.Add(new TextBlock { Text = plugin.Error, Foreground = new SolidColorBrush(Microsoft.UI.Colors.OrangeRed), TextWrapping = TextWrapping.Wrap });

            var toggle = new ToggleSwitch
            {
                IsOn = plugin.State == PluginState.Active,
                IsEnabled = plugin.State != PluginState.Incompatible,
                Tag = plugin.Manifest.Id,
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.Toggled += Toggle_Toggled;
            var row = new Grid { Padding = new Thickness(16), Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(96, 36, 36, 36)) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(details);
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);
            _list.Children.Add(row);
        }
        _refreshing = false;
    }

    private async void Toggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_refreshing || sender is not ToggleSwitch { Tag: string pluginId } toggle) return;
        toggle.IsEnabled = false;
        await _setEnabled(pluginId, toggle.IsOn);
        RefreshList();
    }

    private static void PositionWindow(Window window, double widthRatio, double heightRatio)
        => SettingsWindow.PositionWindow(window, widthRatio, heightRatio);
}
