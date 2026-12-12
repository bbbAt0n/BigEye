using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using HardwareOverlay.Interop;
using HardwareOverlay.Models;
using HardwareOverlay.Services;
using HardwareOverlay.ViewModels;
using Forms = System.Windows.Forms;

namespace HardwareOverlay;

public partial class MainWindow : Window
{
    private const double SnapDistance = 14;
    private const double DefaultMargin = 16;
    // Transparent room around the card for its shadow (the root Grid's Margin in MainWindow.xaml).
    // Snapping and clamping use the card's edges, not the window's.
    private const double ShadowInset = 12;

    private readonly AppSettings _settings;
    private readonly OverlayViewModel _viewModel = new();
    private readonly HardwareMonitorService _monitor = new();
    private readonly TrayIconService _tray;
    private readonly ContextMenu _trayMenu;

    private bool _dragging;
    private Point _dragStartCursor;
    private Point _dragStartWindow;
    private bool _closing;

    public MainWindow(AppSettings settings)
    {
        InitializeComponent();

        _settings = settings;
        DataContext = _viewModel;
        Topmost = settings.Topmost;
        ApplyLayout(settings.Layout, save: false);
        ApplyStyle(settings.Style, save: false);
        SetMascotVisible(settings.ShowMascot, save: false);
        ApplyTransparency(settings.Transparency, save: false);

        if (settings.Left is double left && settings.Top is double top)
        {
            Left = left;
            Top = top;
        }

        Card.ContextMenu = BuildContextMenu();
        _trayMenu = BuildContextMenu();
        _trayMenu.Placement = PlacementMode.MousePoint;

        _tray = new TrayIconService("Big Eye");
        _tray.LeftClick += ToggleVisibility;
        _tray.RightClick += ShowTrayMenu;

        _monitor.SnapshotReady += OnSnapshot;

        Card.SizeChanged += (_, _) => ClipShadowToOutside();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    // ---------------------------------------------------------------- lifecycle

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        // Tool window: keeps the overlay out of Alt+Tab.
        var hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle | NativeMethods.WS_EX_TOOLWINDOW);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_settings.Left is null || _settings.Top is null || !IsOnAnyScreen())
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth + ShadowInset - DefaultMargin;
            Top = wa.Top - ShadowInset + DefaultMargin;
        }
        _monitor.Start();
    }

    private void OnSnapshot(HardwareSnapshot snapshot)
    {
        if (Dispatcher.HasShutdownStarted)
            return;
        Dispatcher.InvokeAsync(() => _viewModel.Update(snapshot), DispatcherPriority.Background);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closing)
            return;
        _closing = true;

        SavePosition();
        _monitor.SnapshotReady -= OnSnapshot;
        _monitor.Dispose();
        _tray.Dispose();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    // ---------------------------------------------------------------- context menu

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();

        var topmost = new MenuItem { Header = "Always on Top" };
        topmost.Click += (_, _) => SetTopmost(!_settings.Topmost);

        var locked = new MenuItem { Header = "Lock Position" };
        locked.Click += (_, _) => SetLocked(!_settings.Locked);

        var horizontal = new MenuItem { Header = "Horizontal Layout" };
        horizontal.Click += (_, _) => ApplyLayout(OverlayLayout.Horizontal);

        var vertical = new MenuItem { Header = "Vertical Layout" };
        vertical.Click += (_, _) => ApplyLayout(OverlayLayout.Vertical);

        var minimal = new MenuItem { Header = "Minimal Style" };
        minimal.Click += (_, _) => ApplyStyle(OverlayStyle.Minimal);

        var detailed = new MenuItem { Header = "Detailed Style" };
        detailed.Click += (_, _) => ApplyStyle(OverlayStyle.Detailed);

        var (transparency, transparencySlider) = BuildTransparencyItem();
        bool transparencyChanged = false;
        transparencySlider.ValueChanged += (_, e) =>
        {
            int percent = (int)Math.Round(e.NewValue);
            if (percent == _settings.Transparency)
                return;
            ApplyTransparency(percent, save: false);    // live while dragging; saved when the menu closes
            transparencyChanged = true;
        };
        menu.Closed += (_, _) =>
        {
            if (!transparencyChanged)
                return;
            transparencyChanged = false;
            SettingsService.Save(_settings);
        };

        var mascot = new MenuItem { Header = "Show Mascot" };
        mascot.Click += (_, _) => SetMascotVisible(!_settings.ShowMascot);

        var hide = new MenuItem();
        hide.Click += (_, _) => ToggleVisibility();

        var exit = new MenuItem { Header = "Exit" };
        exit.Click += (_, _) => Close();

        menu.Items.Add(topmost);
        menu.Items.Add(locked);
        menu.Items.Add(new Separator());
        menu.Items.Add(horizontal);
        menu.Items.Add(vertical);
        menu.Items.Add(new Separator());
        menu.Items.Add(minimal);
        menu.Items.Add(detailed);
        menu.Items.Add(mascot);
        menu.Items.Add(new Separator());
        menu.Items.Add(transparency);
        menu.Items.Add(new Separator());
        menu.Items.Add(hide);
        menu.Items.Add(exit);

        // Refresh check marks each time so both menus (widget + tray) stay in sync.
        menu.Opened += (_, _) =>
        {
            topmost.IsChecked = _settings.Topmost;
            locked.IsChecked = _settings.Locked;
            horizontal.IsChecked = _settings.Layout == OverlayLayout.Horizontal;
            vertical.IsChecked = _settings.Layout == OverlayLayout.Vertical;
            minimal.IsChecked = _settings.Style == OverlayStyle.Minimal;
            detailed.IsChecked = _settings.Style == OverlayStyle.Detailed;
            mascot.IsChecked = _settings.ShowMascot;
            mascot.IsEnabled = _settings.Style == OverlayStyle.Detailed;
            transparencySlider.Value = _settings.Transparency;
            hide.Header = IsVisible ? "Hide to Tray" : "Show Overlay";
        };

        return menu;
    }

    /// <summary>
    /// A menu row with a label, the current percentage and a slider. It stays open while you drag,
    /// and has no check-mark column action of its own.
    /// </summary>
    private static (MenuItem Item, Slider Slider) BuildTransparencyItem()
    {
        var slider = new Slider
        {
            Minimum = 0,
            Maximum = AppSettings.MaxTransparency,
            SmallChange = 1,
            LargeChange = 5,
            IsSnapToTickEnabled = true,
            TickFrequency = 1,
            Margin = new Thickness(0, 6, 0, 0),
            Style = (Style)Application.Current.FindResource("MenuSlider")
        };

        var value = new TextBlock { Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)) };
        value.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(Slider.Value))
        {
            Source = slider,
            StringFormat = "{0:0}%"
        });
        DockPanel.SetDock(value, Dock.Right);

        var heading = new DockPanel();
        heading.Children.Add(value);
        heading.Children.Add(new TextBlock { Text = "Transparency" });

        var panel = new StackPanel { Width = 170, Margin = new Thickness(0, 2, 0, 2) };
        panel.Children.Add(heading);
        panel.Children.Add(slider);

        var item = new MenuItem { Header = panel, StaysOpenOnClick = true };
        return (item, slider);
    }

    private void ShowTrayMenu()
    {
        _trayMenu.IsOpen = true;
        // Without foreground activation a popup opened from the tray never closes on outside clicks.
        if (PresentationSource.FromVisual(_trayMenu) is HwndSource source)
            NativeMethods.SetForegroundWindow(source.Handle);
    }

    private void SetTopmost(bool value)
    {
        _settings.Topmost = value;
        Topmost = value;
        SettingsService.Save(_settings);
    }

    private void SetLocked(bool value)
    {
        _settings.Locked = value;
        SettingsService.Save(_settings);
    }

    private void ApplyLayout(OverlayLayout layout, bool save = true)
    {
        _settings.Layout = layout;
        bool vertical = layout == OverlayLayout.Vertical;
        var orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
        MinimalPanel.Orientation = orientation;
        DetailedTiles.Orientation = orientation;
        // The mascot stands at the left end of a horizontal card, or on top of a vertical one.
        DockPanel.SetDock(MascotView, vertical ? Dock.Top : Dock.Left);
        MascotView.Margin = vertical ? new Thickness(0, 6, 0, 8) : new Thickness(6, 0, 8, 0);
        MascotView.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        _viewModel.IsVertical = vertical;
        UpdateCardPadding();

        if (save)
            SaveAndRefit();
    }

    private void ApplyStyle(OverlayStyle style, bool save = true)
    {
        _settings.Style = style;
        bool detailed = style == OverlayStyle.Detailed;
        MinimalPanel.Visibility = detailed ? Visibility.Collapsed : Visibility.Visible;
        DetailedPanel.Visibility = detailed ? Visibility.Visible : Visibility.Collapsed;
        UpdateCardPadding();

        if (save)
            SaveAndRefit();
    }

    private void SetMascotVisible(bool value, bool save = true)
    {
        _settings.ShowMascot = value;
        // Collapsing it also stops its animations (it watches its own visibility).
        MascotView.Visibility = value ? Visibility.Visible : Visibility.Collapsed;

        if (save)
            SaveAndRefit();
    }

    /// <summary>Sets how see-through the card's background is (0 solid .. MaxTransparency mostly glass).</summary>
    private void ApplyTransparency(int percent, bool save = true)
    {
        percent = Math.Clamp(percent, 0, AppSettings.MaxTransparency);
        _settings.Transparency = percent;
        double opacity = 1 - percent / 100.0;

        // Only the background fades; text, graphs and the mascot stay fully opaque.
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(opacity * 255), 0x14, 0x14, 0x16));
        brush.Freeze();
        Card.Background = brush;
        // A lighter card gets a lighter shadow around it.
        ShadowLayer.Opacity = 0.4 + 0.6 * opacity;

        if (save)
            SettingsService.Save(_settings);
    }

    /// <summary>
    /// Shows the shadow only outside the card. The shadow layer is a solid dark shape (the drop shadow needs one);
    /// without this, a see-through card would show that shape instead of the desktop.
    /// </summary>
    private void ClipShadowToOutside()
    {
        double w = Card.ActualWidth, h = Card.ActualHeight;
        if (w <= 0 || h <= 0)
            return;
        const double room = 40;     // more than the shadow's blur, so none of it is cut off
        var outside = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(-room, -room, w + 2 * room, h + 2 * room)),
            new RectangleGeometry(new Rect(0, 0, w, h), 14, 14));
        outside.Freeze();
        ShadowHost.Clip = outside;
    }

    private void UpdateCardPadding()
    {
        // Minimal cells carry their own spacing (10 px sides when horizontal, 6 px top/bottom when vertical);
        // detailed tiles carry 3 px, so the card adds an even 7 px around them.
        Card.Padding = _settings.Style == OverlayStyle.Detailed
            ? new Thickness(7)
            : _settings.Layout == OverlayLayout.Vertical
                ? new Thickness(16, 8, 16, 8)
                : new Thickness(6, 12, 6, 12);
    }

    private void SaveAndRefit()
    {
        SettingsService.Save(_settings);
        // The window resizes to its new content; keep it inside the work area.
        Dispatcher.InvokeAsync(ClampToWorkArea, DispatcherPriority.Loaded);
    }

    private void ToggleVisibility()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        Show();
        // Re-assert z-order after being hidden.
        Topmost = false;
        Topmost = _settings.Topmost;
    }

    // ---------------------------------------------------------------- dragging & snapping

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.Locked)
            return;

        _dragging = true;
        _dragStartCursor = CursorInDips(e);
        _dragStartWindow = new Point(Left, Top);
        Card.CaptureMouse();
        e.Handled = true;
    }

    private void Card_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
            return;

        var cursor = CursorInDips(e);
        double x = _dragStartWindow.X + (cursor.X - _dragStartCursor.X);
        double y = _dragStartWindow.Y + (cursor.Y - _dragStartCursor.Y);

        var wa = GetWorkAreaInDips(cursor);
        double w = ActualWidth, h = ActualHeight, m = ShadowInset;

        if (Math.Abs(x + m - wa.Left) < SnapDistance) x = wa.Left - m;
        else if (Math.Abs(x + w - m - wa.Right) < SnapDistance) x = wa.Right - w + m;

        if (Math.Abs(y + m - wa.Top) < SnapDistance) y = wa.Top - m;
        else if (Math.Abs(y + h - m - wa.Bottom) < SnapDistance) y = wa.Bottom - h + m;

        Left = x;
        Top = y;
    }

    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
            return;
        Card.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void Card_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_dragging)
            return;
        _dragging = false;
        SavePosition();
    }

    private void SavePosition()
    {
        if (double.IsNaN(Left) || double.IsNaN(Top))
            return;
        _settings.Left = Math.Round(Left, 1);
        _settings.Top = Math.Round(Top, 1);
        SettingsService.Save(_settings);
    }

    private void ClampToWorkArea()
    {
        var wa = GetWorkAreaInDips(new Point(Left + ActualWidth / 2, Top + ActualHeight / 2));
        Left = Math.Max(wa.Left - ShadowInset, Math.Min(Left, wa.Right - ActualWidth + ShadowInset));
        Top = Math.Max(wa.Top - ShadowInset, Math.Min(Top, wa.Bottom - ActualHeight + ShadowInset));
        SavePosition();
    }

    // ---------------------------------------------------------------- screen helpers (DIP <-> device pixels)

    private Point CursorInDips(MouseEventArgs e) => FromDevice(PointToScreen(e.GetPosition(this)));

    private Matrix DeviceToDip =>
        PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;

    private Matrix DipToDevice =>
        PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;

    private Point FromDevice(Point devicePoint) => DeviceToDip.Transform(devicePoint);

    private Rect GetWorkAreaInDips(Point dipPoint)
    {
        var device = DipToDevice.Transform(dipPoint);
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)device.X, (int)device.Y));
        var wa = screen.WorkingArea;
        return new Rect(FromDevice(new Point(wa.Left, wa.Top)), FromDevice(new Point(wa.Right, wa.Bottom)));
    }

    private bool IsOnAnyScreen()
    {
        var device = DipToDevice.Transform(new Point(Left + ActualWidth / 2, Top + ActualHeight / 2));
        var center = new System.Drawing.Point((int)device.X, (int)device.Y);
        return Forms.Screen.AllScreens.Any(s => s.WorkingArea.Contains(center));
    }
}
