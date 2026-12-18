using System.Drawing;
using System.Windows.Forms;

namespace HardwareOverlay.Services;

/// <summary>System tray icon. Left-click and right-click are surfaced as events; the menu itself is WPF.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;

    public event Action? LeftClick;
    public event Action? RightClick;

    public TrayIconService(string tooltip)
    {
        _icon = LoadIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = tooltip,
            Visible = true
        };
        _notifyIcon.MouseUp += OnMouseUp;
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            LeftClick?.Invoke();
        else if (e.Button == MouseButtons.Right)
            RightClick?.Invoke();
    }

    private static Icon LoadIcon()
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/BigEye.ico"))
            ?? throw new InvalidOperationException("Application icon resource 'Assets/BigEye.ico' was not found.");
        using var stream = resource.Stream;
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _notifyIcon.MouseUp -= OnMouseUp;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
