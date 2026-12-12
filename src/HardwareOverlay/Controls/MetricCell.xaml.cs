using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HardwareOverlay.Controls;

/// <summary>
/// One metric in the minimal style: a small label, a value with a dimmer unit, and a slim bar that
/// eases to its new level. Horizontal layout stacks label / value / bar; vertical layout puts label
/// and value on one line.
/// </summary>
public partial class MetricCell : UserControl
{
    private static readonly Duration BarAnimation = TimeSpan.FromMilliseconds(550);

    public static readonly DependencyProperty LabelProperty = Register(nameof(Label), "");
    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), "—");
    public static readonly DependencyProperty UnitProperty = Register(nameof(Unit), "");

    public static readonly DependencyProperty ValueBrushProperty = DependencyProperty.Register(
        nameof(ValueBrush), typeof(Brush), typeof(MetricCell), new PropertyMetadata(Brushes.White));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(MetricCell), new PropertyMetadata(Brushes.White));

    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(double), typeof(MetricCell), new PropertyMetadata(0d, OnPercentChanged));

    public static readonly DependencyProperty VerticalProperty = DependencyProperty.Register(
        nameof(Vertical), typeof(bool), typeof(MetricCell), new PropertyMetadata(false, OnLayoutChanged));

    public static readonly DependencyProperty HorizontalWidthProperty = DependencyProperty.Register(
        nameof(HorizontalWidth), typeof(double), typeof(MetricCell), new PropertyMetadata(110d, OnLayoutChanged));

    public static readonly DependencyProperty VerticalWidthProperty = DependencyProperty.Register(
        nameof(VerticalWidth), typeof(double), typeof(MetricCell), new PropertyMetadata(196d, OnLayoutChanged));

    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint), typeof(string), typeof(MetricCell),
        new PropertyMetadata(null, (d, e) => ((MetricCell)d)._hint.Text = e.NewValue as string));

    private readonly HoverHint _hint;

    public MetricCell()
    {
        InitializeComponent();
        LayoutRoot.DataContext = this;
        _hint = new HoverHint(this);
        ApplyLayout();
    }

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public Brush ValueBrush { get => (Brush)GetValue(ValueBrushProperty); set => SetValue(ValueBrushProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public double Percent { get => (double)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public bool Vertical { get => (bool)GetValue(VerticalProperty); set => SetValue(VerticalProperty, value); }
    public double HorizontalWidth { get => (double)GetValue(HorizontalWidthProperty); set => SetValue(HorizontalWidthProperty, value); }
    public double VerticalWidth { get => (double)GetValue(VerticalWidthProperty); set => SetValue(VerticalWidthProperty, value); }

    /// <summary>Shown on hover; normally null, set only when the value is missing and why.</summary>
    public string? Hint { get => (string?)GetValue(HintProperty); set => SetValue(HintProperty, value); }

    private static DependencyProperty Register(string name, string fallback) =>
        DependencyProperty.Register(name, typeof(string), typeof(MetricCell), new PropertyMetadata(fallback));

    private static void OnPercentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var cell = (MetricCell)d;
        var target = Math.Clamp((double)e.NewValue / 100d, 0d, 1d);
        var animation = new DoubleAnimation(target, BarAnimation)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        cell.FillScale.BeginAnimation(ScaleTransform.ScaleXProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private static void OnLayoutChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((MetricCell)d).ApplyLayout();

    private void ApplyLayout()
    {
        if (Vertical)
        {
            // LABEL ............ 19.4 / 31.1 GB
            // ▬▬▬▬▬▬▬▬▬▬──────────────────────
            Width = VerticalWidth;
            Margin = new Thickness(0, 6, 0, 6);
            Place(ValueText, row: 0, column: 1, span: 1);
            ValueText.HorizontalAlignment = HorizontalAlignment.Right;
            ValueText.Margin = new Thickness(12, 0, 0, 0);
            Bar.Margin = new Thickness(0, 6, 0, 0);
        }
        else
        {
            // LABEL
            // 19.4 / 31.1 GB
            // ▬▬▬▬▬▬▬──────
            Width = HorizontalWidth;
            Margin = new Thickness(10, 0, 10, 0);
            Place(ValueText, row: 1, column: 0, span: 2);
            ValueText.HorizontalAlignment = HorizontalAlignment.Left;
            ValueText.Margin = new Thickness(0, 3, 0, 0);
            Bar.Margin = new Thickness(0, 8, 0, 0);
        }
        Place(Bar, row: 2, column: 0, span: 2);
    }

    private static void Place(UIElement element, int row, int column, int span)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetColumnSpan(element, span);
    }
}
