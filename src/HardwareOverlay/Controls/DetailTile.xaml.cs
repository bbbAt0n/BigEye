using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HardwareOverlay.Controls;

/// <summary>
/// One metric in the detailed style: icon, label and usage/load on top, a large value,
/// a one-minute history graph, and a footnote (free memory, power, clock, or why a value is missing).
/// </summary>
public partial class DetailTile : UserControl
{
    public static readonly DependencyProperty LabelProperty = RegisterString(nameof(Label), "");
    public static readonly DependencyProperty ValueProperty = RegisterString(nameof(Value), "—");
    public static readonly DependencyProperty UnitProperty = RegisterString(nameof(Unit), "");
    public static readonly DependencyProperty BadgeProperty = RegisterString(nameof(Badge), "");
    public static readonly DependencyProperty FootnoteProperty = RegisterString(nameof(Footnote), "");

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(Geometry), typeof(DetailTile), new PropertyMetadata(null));

    public static readonly DependencyProperty ValueBrushProperty = DependencyProperty.Register(
        nameof(ValueBrush), typeof(Brush), typeof(DetailTile), new PropertyMetadata(Brushes.White));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(DetailTile), new PropertyMetadata(Brushes.White));

    public static readonly DependencyProperty HistoryProperty = DependencyProperty.Register(
        nameof(History), typeof(IReadOnlyList<double>), typeof(DetailTile), new PropertyMetadata(null));

    public static readonly DependencyProperty VerticalProperty = DependencyProperty.Register(
        nameof(Vertical), typeof(bool), typeof(DetailTile),
        new PropertyMetadata(false, (d, _) => ((DetailTile)d).ApplyLayout()));

    private const double HorizontalWidth = 152;
    private const double VerticalWidth = 244;

    public DetailTile()
    {
        InitializeComponent();
        LayoutRoot.DataContext = this;
        ApplyLayout();
    }

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public string Badge { get => (string)GetValue(BadgeProperty); set => SetValue(BadgeProperty, value); }
    public string Footnote { get => (string)GetValue(FootnoteProperty); set => SetValue(FootnoteProperty, value); }
    public Geometry? Icon { get => (Geometry?)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public Brush ValueBrush { get => (Brush)GetValue(ValueBrushProperty); set => SetValue(ValueBrushProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public IReadOnlyList<double>? History { get => (IReadOnlyList<double>?)GetValue(HistoryProperty); set => SetValue(HistoryProperty, value); }
    public bool Vertical { get => (bool)GetValue(VerticalProperty); set => SetValue(VerticalProperty, value); }

    private static DependencyProperty RegisterString(string name, string fallback) =>
        DependencyProperty.Register(name, typeof(string), typeof(DetailTile), new PropertyMetadata(fallback));

    private void ApplyLayout()
    {
        Width = Vertical ? VerticalWidth : HorizontalWidth;
        Margin = Vertical ? new Thickness(0, 3, 0, 3) : new Thickness(3, 0, 3, 0);
    }
}
