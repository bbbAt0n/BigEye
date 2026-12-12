using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace HardwareOverlay.Controls;

/// <summary>
/// A tooltip that opens by itself on hover. WPF's ToolTipService only shows tooltips in the
/// active window, and the overlay never takes focus, so the normal ToolTip property never shows.
/// </summary>
internal sealed class HoverHint
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(350);

    private readonly FrameworkElement _owner;
    private readonly ToolTip _tip;
    private readonly DispatcherTimer _timer;
    private string? _text;

    public HoverHint(FrameworkElement owner)
    {
        _owner = owner;
        _tip = new ToolTip { PlacementTarget = owner, Placement = PlacementMode.Bottom, VerticalOffset = 6 };
        _timer = new DispatcherTimer { Interval = Delay };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (_owner.IsMouseOver && !string.IsNullOrEmpty(_text))
                _tip.IsOpen = true;
        };

        owner.MouseEnter += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_text))
                _timer.Start();
        };
        owner.MouseLeave += (_, _) => Close();
        // Starting a drag hides the hint.
        owner.PreviewMouseLeftButtonDown += (_, _) => Close();
    }

    public string? Text
    {
        get => _text;
        set
        {
            _text = value;
            _tip.Content = value;
            if (string.IsNullOrEmpty(value))
                Close();
        }
    }

    private void Close()
    {
        _timer.Stop();
        _tip.IsOpen = false;
    }
}
