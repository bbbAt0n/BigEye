using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using HardwareOverlay.Interop;

namespace HardwareOverlay.Services;

/// <summary>System tray icon. Left-click and right-click are surfaced as events; the menu itself is WPF.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private readonly IntPtr _iconHandle;

    public event Action? LeftClick;
    public event Action? RightClick;

    public TrayIconService(string tooltip)
    {
        (_icon, _iconHandle) = CreateIcon();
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

    /// <summary>Draws a small dark rounded tile with three accent bars, so no .ico file is needed.</summary>
    private static (Icon Icon, IntPtr Handle) CreateIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using (var path = RoundedRect(new RectangleF(1, 1, 30, 30), 7))
            using (var bg = new SolidBrush(Color.FromArgb(255, 32, 32, 32)))
            using (var border = new Pen(Color.FromArgb(90, 255, 255, 255), 1.5f))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }

            using var accent = new SolidBrush(Color.FromArgb(255, 0x60, 0xCD, 0xFF));
            g.FillRectangle(accent, 8, 17, 4, 8);
            g.FillRectangle(accent, 14, 11, 4, 14);
            g.FillRectangle(accent, 20, 7, 4, 18);
        }

        var handle = bitmap.GetHicon();
        return (Icon.FromHandle(handle), handle);
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.MouseUp -= OnMouseUp;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
        NativeMethods.DestroyIcon(_iconHandle);
    }
}
