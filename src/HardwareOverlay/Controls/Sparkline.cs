using System.Windows;
using System.Windows.Media;
using HardwareOverlay.ViewModels;

namespace HardwareOverlay.Controls;

/// <summary>
/// A small history graph: a line with a soft fill underneath, newest sample on the right.
/// Values are 0–100. Drawn directly in OnRender (no child elements) and only when a new
/// sample arrives, so it costs next to nothing.
/// </summary>
public sealed class Sparkline : FrameworkElement
{
    private static readonly Brush BaselineBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)));

    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((Sparkline)d).RebuildPaint()));

    private Pen _pen = null!;
    private Brush _fill = null!;
    private Brush _dot = null!;

    public Sparkline()
    {
        RebuildPaint();
    }

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    private void RebuildPaint()
    {
        var color = Stroke is SolidColorBrush solid ? solid.Color : Colors.White;
        _dot = Freeze(new SolidColorBrush(color));
        _pen = new Pen(_dot, 1.4) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        _pen.Freeze();
        _fill = Freeze(new LinearGradientBrush(
            Color.FromArgb(0x55, color.R, color.G, color.B),
            Color.FromArgb(0x00, color.R, color.G, color.B),
            new Point(0, 0), new Point(0, 1)));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0)
            return;

        dc.DrawRectangle(BaselineBrush, null, new Rect(0, h - 1, w, 1));

        var values = Values;
        if (values is null || values.Count < 2)
            return;

        int capacity = OverlayViewModel.HistoryLength;
        int count = Math.Min(values.Count, capacity);
        int first = values.Count - count;
        double step = (w - 3) / (capacity - 1);
        double x0 = (w - 3) - (count - 1) * step;           // right-aligned; 3 px room for the end dot
        double Y(double v) => 2 + (h - 4) * (1 - Math.Clamp(v, 0, 100) / 100);

        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(new Point(x0, Y(values[first])), isFilled: false, isClosed: false);
            for (int i = 1; i < count; i++)
                ctx.LineTo(new Point(x0 + i * step, Y(values[first + i])), isStroked: true, isSmoothJoin: true);
        }
        line.Freeze();

        var area = new StreamGeometry();
        using (var ctx = area.Open())
        {
            ctx.BeginFigure(new Point(x0, h), isFilled: true, isClosed: true);
            for (int i = 0; i < count; i++)
                ctx.LineTo(new Point(x0 + i * step, Y(values[first + i])), isStroked: false, isSmoothJoin: false);
            ctx.LineTo(new Point(x0 + (count - 1) * step, h), isStroked: false, isSmoothJoin: false);
        }
        area.Freeze();

        dc.DrawGeometry(_fill, null, area);
        dc.DrawGeometry(null, _pen, line);

        var last = new Point(x0 + (count - 1) * step, Y(values[values.Count - 1]));
        dc.DrawEllipse(_dot, null, last, 2, 2);
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
