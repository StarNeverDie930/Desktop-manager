using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using WinDesktopManager.Plugin.Abstractions;
using WinDesktopManager.Platform.Windows;
using Windows.Graphics;

namespace WinDesktopManager.App;

public enum CardSurfaceStyle { Gray, Acrylic }

public sealed class FloatingCardHost : IDisposable
{
    private readonly Dictionary<Guid, FloatingCardWindow> _windows = [];
    private bool _isVisible = true;
    private bool _isEditMode;
    private CardSurfaceStyle _surfaceStyle = CardSurfaceStyle.Acrylic;
    private RectInt32 _workArea;

    public event EventHandler<CardViewModel>? ResizeRequested;
    public event EventHandler<CardViewModel>? RemoveRequested;

    public void Sync(IReadOnlyList<CardViewModel> cards, RectInt32 workArea)
    {
        RuntimeTrace.Write($"FloatingCardHost.Sync begin cards={cards.Count}");
        _workArea = workArea;
        var activeCards = cards
            .Where(card => !card.Instance.IsDormant)
            .OrderBy(card => card.Instance.Row)
            .ThenBy(card => card.Instance.Column)
            .ToArray();
        var activeIds = activeCards.Select(card => card.Instance.InstanceId).ToHashSet();
        foreach (var obsolete in _windows.Keys.Where(id => !activeIds.Contains(id)).ToArray())
        {
            _windows[obsolete].Dispose();
            _windows.Remove(obsolete);
        }

        foreach (var card in activeCards)
        {
            if (!_windows.TryGetValue(card.Instance.InstanceId, out var window))
            {
                RuntimeTrace.Write($"Creating card window {card.Provider.Descriptor.Id}");
                window = new FloatingCardWindow(card);
                window.ResizeRequested += (_, viewModel) => ResizeRequested?.Invoke(this, viewModel);
                window.RemoveRequested += (_, viewModel) => RemoveRequested?.Invoke(this, viewModel);
                _windows.Add(card.Instance.InstanceId, window);
            }
            window.Update(card);
            RuntimeTrace.Write($"Updated card window {card.Provider.Descriptor.Id}");
            window.SetEditMode(_isEditMode);
            window.SetSurfaceStyle(_surfaceStyle);
        }

        ArrangeWindows(activeCards, workArea);
        RuntimeTrace.Write("FloatingCardHost.Sync end");
    }

    public async Task ShowAnimatedAsync(RectInt32 workArea, CancellationToken cancellationToken)
    {
        _isVisible = true;
        _workArea = workArea;
        await Task.WhenAll(_windows.Values.Select(window => window.AnimateInAsync(workArea.X + workArea.Width, cancellationToken)));
    }

    public async Task HideAnimatedAsync(CancellationToken cancellationToken)
    {
        _isVisible = false;
        await Task.WhenAll(_windows.Values.Select(window => window.AnimateOutAsync(_workArea.X + _workArea.Width, cancellationToken)));
    }

    public void SetEditMode(bool isEditMode)
    {
        _isEditMode = isEditMode;
        foreach (var window in _windows.Values) window.SetEditMode(isEditMode);
    }

    public void SetSurfaceStyle(CardSurfaceStyle style)
    {
        _surfaceStyle = style;
        foreach (var window in _windows.Values) window.SetSurfaceStyle(style);
    }

    public void Dispose()
    {
        foreach (var window in _windows.Values) window.Dispose();
        _windows.Clear();
        GC.SuppressFinalize(this);
    }

    private void ArrangeWindows(CardViewModel[] cards, RectInt32 workArea)
    {
        if (cards.Length == 0) return;

        var gap = Math.Max(1, (int)Math.Round(workArea.Height * 0.022));
        var rightMargin = Math.Max(1, (int)Math.Round(workArea.Width * 0.012));
        var topOffset = Math.Max(1, (int)Math.Round(workArea.Height * 0.11));
        var panelWidth = (int)Math.Round(Math.Min(workArea.Width * 0.32, workArea.Height * 0.56));
        panelWidth = Math.Max(2, Math.Min(panelWidth, workArea.Width - (rightMargin * 2)));
        var columnWidth = Math.Max(1, (panelWidth - gap) / 2);
        var rowHeight = Math.Max(1, (int)Math.Round(workArea.Height * 0.15));
        var panelLeft = workArea.X + workArea.Width - rightMargin - panelWidth;
        var panelTop = workArea.Y + topOffset;
        var panelBottom = workArea.Y + workArea.Height - gap;
        var nextY = new[] { panelTop, panelTop };

        foreach (var card in cards)
        {
            var spansBothColumns = card.Instance.Size.Columns > 1;
            var column = Math.Clamp(card.Instance.Column, 0, 1);
            var width = spansBothColumns ? panelWidth : columnWidth;
            var x = spansBothColumns
                ? panelLeft
                : panelLeft + (column * (columnWidth + gap));
            var y = spansBothColumns ? Math.Max(nextY[0], nextY[1]) : nextY[column];
            var semanticHeight = (rowHeight * Math.Max(1, card.Instance.Size.Rows))
                + (gap * Math.Max(0, card.Instance.Size.Rows - 1));
            var remainingHeight = Math.Max(1, panelBottom - y);
            var height = Math.Min(remainingHeight, semanticHeight);

            _windows[card.Instance.InstanceId].SetBounds(new RectInt32(x, y, width, height), _isVisible);
            if (spansBothColumns)
            {
                nextY[0] = y + height + gap;
                nextY[1] = nextY[0];
            }
            else
            {
                nextY[column] = y + height + gap;
            }
        }
    }
}

internal sealed class FloatingCardWindow : Window, IDisposable
{
    private readonly Grid _root = new();
    private readonly StackPanel _body = new() { Spacing = 10 };
    private readonly TextBlock _title = new() { FontSize = 17, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 4, Visibility = Visibility.Collapsed };
    private readonly Border _surface;
    private readonly AppWindow _appWindow;
    private readonly nint _windowHandle;
    private CardViewModel _viewModel;
    private RectInt32 _currentBounds;
    private bool _allowClose;

    public FloatingCardWindow(CardViewModel viewModel)
    {
        _viewModel = viewModel;
        Title = viewModel.Provider.Descriptor.DisplayName;
        SystemBackdrop = new DesktopAcrylicBackdrop();
        _root.Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(22, 20, 20, 20));

        var header = new Grid { Height = 42, Padding = new Thickness(14, 8, 8, 4) };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_title);
        var resize = new Button { Content = new FontIcon { Glyph = "\uE8A7", FontSize = 14 }, Padding = new Thickness(8, 3, 8, 3) };
        ToolTipService.SetToolTip(resize, "调整尺寸");
        resize.Click += (_, _) => ResizeRequested?.Invoke(this, _viewModel);
        var remove = new Button { Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 }, Padding = new Thickness(8, 3, 8, 3) };
        ToolTipService.SetToolTip(remove, "删除卡片");
        remove.Click += (_, _) => RemoveRequested?.Invoke(this, _viewModel);
        _actions.Children.Add(resize);
        _actions.Children.Add(remove);
        Grid.SetColumn(_actions, 1);
        header.Children.Add(_actions);

        var cardLayout = new Grid();
        cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cardLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        cardLayout.Children.Add(header);
        var contentScroller = new ScrollViewer
        {
            Content = _body,
            Padding = new Thickness(14, 4, 14, 14),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Grid.SetRow(contentScroller, 1);
        cardLayout.Children.Add(contentScroller);

        _surface = new Border
        {
            Margin = new Thickness(1),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(112, 24, 24, 24)),
            Child = cardLayout
        };
        _root.Children.Add(_surface);
        Content = _root;

        var handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        _windowHandle = handle;
        _appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(handle));
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(header);
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;
            presenter.IsAlwaysOnTop = true;
        }
        FlyoutWindowStyle.ApplyVisualChrome(handle);
        _appWindow.Closing += (_, args) =>
        {
            if (_allowClose) return;
            args.Cancel = true;
            _appWindow.Hide();
        };
        _root.SetValue(AutomationProperties.AutomationIdProperty, $"FloatingCard_{viewModel.Provider.Descriptor.Id}_{viewModel.Instance.InstanceId}");
    }

    public event EventHandler<CardViewModel>? ResizeRequested;
    public event EventHandler<CardViewModel>? RemoveRequested;

    public void SetEditMode(bool isEditMode)
        => _actions.Visibility = isEditMode ? Visibility.Visible : Visibility.Collapsed;

    public void SetSurfaceStyle(CardSurfaceStyle style)
    {
        if (style == CardSurfaceStyle.Acrylic)
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
            _surface.Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(112, 24, 24, 24));
        }
        else
        {
            SystemBackdrop = null;
            _surface.Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 42, 42, 42));
        }
    }

    public void Update(CardViewModel viewModel)
    {
        _viewModel = viewModel;
        _title.Text = viewModel.Provider.Descriptor.DisplayName;
        _body.Children.Clear();
        if (viewModel.Snapshot?.Error is { } error)
        {
            _body.Children.Add(new TextBlock { Text = error, Foreground = new SolidColorBrush(Colors.OrangeRed), TextWrapping = TextWrapping.Wrap });
            return;
        }
        if (viewModel.Snapshot is null)
        {
            _body.Children.Add(new ProgressRing { IsActive = true });
            return;
        }
        foreach (var element in viewModel.Snapshot.Elements) _body.Children.Add(RenderElement(element));
    }

    public void SetBounds(RectInt32 bounds, bool visible)
    {
        _currentBounds = bounds;
        _appWindow.MoveAndResize(bounds);
        if (visible)
        {
            _appWindow.Show();
            FlyoutWindowStyle.ApplyVisualChrome(_windowHandle);
        }
        else _appWindow.Hide();
    }

    public void Hide() => _appWindow.Hide();

    public async Task AnimateInAsync(int rightEdge, CancellationToken cancellationToken)
    {
        var hiddenX = rightEdge + 8;
        _appWindow.MoveAndResize(_currentBounds with { X = hiddenX });
        _appWindow.Show();
        FlyoutWindowStyle.ApplyVisualChrome(_windowHandle);
        for (var step = 1; step <= 10; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var progress = 1 - Math.Pow(1 - step / 10d, 3);
            var x = hiddenX + (int)((_currentBounds.X - hiddenX) * progress);
            _appWindow.MoveAndResize(_currentBounds with { X = x });
            await Task.Delay(12, cancellationToken);
        }
        _appWindow.MoveAndResize(_currentBounds);
    }

    public async Task AnimateOutAsync(int rightEdge, CancellationToken cancellationToken)
    {
        var startX = _currentBounds.X;
        for (var step = 1; step <= 8; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var progress = step / 8d;
            var x = startX + (int)((rightEdge + 8 - startX) * progress);
            _appWindow.MoveAndResize(_currentBounds with { X = x });
            await Task.Delay(10, cancellationToken);
        }
        _appWindow.Hide();
        _appWindow.MoveAndResize(_currentBounds);
    }

    public void Dispose()
    {
        _allowClose = true;
        Close();
        GC.SuppressFinalize(this);
    }

    private FrameworkElement RenderElement(CardElement element)
    {
        FrameworkElement control = element switch
        {
            CardText text => new TextBlock { Text = text.Text, FontSize = text.Style == "Display" ? 36 : text.Style == "Title" ? 20 : 14, TextWrapping = TextWrapping.Wrap },
            CardImage image => new Image { Source = CreateImageSource(image.Source), Stretch = Stretch.UniformToFill, MaxHeight = 220 },
            CardIcon => new FontIcon { Glyph = "\uE8B7", FontSize = 28 },
            CardProgress progress => new ProgressBar { Value = progress.Value, Maximum = 100 },
            CardKeyValue values => CreateKeyValuePanel(values.Values),
            CardButton button => CreateActionButton(button),
            CardContainer container => CreateContainer(container),
            _ => new TextBlock { Text = "不支持的卡片元素" }
        };
        control.SetValue(AutomationProperties.AutomationIdProperty, element.AutomationId);
        return control;
    }

    private Button CreateActionButton(CardButton element)
    {
        var button = new Button { Content = element.Label };
        button.Click += async (_, _) => await _viewModel.Provider.HandleActionAsync(new CardAction(element.ActionId), CancellationToken.None);
        return button;
    }

    private StackPanel CreateContainer(CardContainer container)
    {
        var panel = new StackPanel { Spacing = 8 };
        foreach (var child in container.Children) panel.Children.Add(RenderElement(child));
        return panel;
    }

    private static StackPanel CreateKeyValuePanel(IReadOnlyDictionary<string, string> values)
    {
        var panel = new StackPanel { Spacing = 6 };
        foreach (var pair in values) panel.Children.Add(new TextBlock { Text = $"{pair.Key}  {pair.Value}" });
        return panel;
    }

    private static BitmapImage? CreateImageSource(string source)
    {
        try { return string.IsNullOrWhiteSpace(source) ? null : new BitmapImage(new Uri(source, UriKind.Absolute)); }
        catch (UriFormatException) { return null; }
    }
}
