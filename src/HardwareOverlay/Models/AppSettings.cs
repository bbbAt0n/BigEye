namespace HardwareOverlay.Models;

public enum OverlayLayout
{
    Horizontal,
    Vertical
}

public enum OverlayStyle
{
    /// <summary>Label, value and a slim bar per metric.</summary>
    Minimal,

    /// <summary>Tiles with an icon, load/usage, a 60-second history graph, power and clocks.</summary>
    Detailed
}

public sealed class AppSettings
{
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool Topmost { get; set; } = true;
    public bool Locked { get; set; }
    public OverlayLayout Layout { get; set; } = OverlayLayout.Horizontal;
    public OverlayStyle Style { get; set; } = OverlayStyle.Detailed;
    public bool ShowMascot { get; set; } = true;
    /// <summary>
    /// How see-through the card's background is, in percent: 0 is solid, <see cref="MaxTransparency"/> is mostly glass.
    /// Text, graphs and the mascot always stay solid.
    /// </summary>
    public int Transparency { get; set; } = 25;

    public const int MaxTransparency = 85;
}
