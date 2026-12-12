namespace HardwareOverlay.Models;

/// <summary>What the mascot is doing, derived from load and temperature.</summary>
public enum MascotMood
{
    /// <summary>Nearly idle: heavy eyelids, slow breathing, a drifting "z".</summary>
    Sleepy,

    /// <summary>Normal use: relaxed lids, steady breathing, blinks now and then.</summary>
    Calm,

    /// <summary>High CPU or GPU load: eyes wide, head swaying, quicker breathing.</summary>
    Busy,

    /// <summary>CPU or GPU temperature in the amber range: a sweat drop.</summary>
    Warm,

    /// <summary>CPU or GPU temperature in the red range: sweating, veins glowing red.</summary>
    Hot
}
