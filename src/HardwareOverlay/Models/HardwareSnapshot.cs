namespace HardwareOverlay.Models;

/// <summary>
/// One polling result. Nullable values mean the sensor is unavailable; the matching note
/// then says why, in a few words.
/// </summary>
public readonly record struct HardwareSnapshot(
    double RamUsedGb,
    double RamTotalGb,
    double? VramUsedGb,
    double? VramTotalGb,
    float? CpuTempC,
    float? GpuTempC,
    string? VramNote = null,
    string? CpuNote = null,
    string? GpuNote = null,
    float? CpuLoadPercent = null,
    float? CpuPowerW = null,
    float? CpuClockMhz = null,
    float? GpuLoadPercent = null,
    float? GpuPowerW = null,
    float? GpuClockMhz = null);
