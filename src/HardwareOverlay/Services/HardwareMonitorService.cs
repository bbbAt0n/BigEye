using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using HardwareOverlay.Interop;
using HardwareOverlay.Models;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace HardwareOverlay.Services;

/// <summary>
/// Polls CPU/GPU sensors (LibreHardwareMonitorLib) and system RAM (GlobalMemoryStatusEx)
/// on a background thread. Only the CPU and the chosen GPU are updated each tick to keep overhead low.
/// On start it writes every sensor it can see to sensors.txt, so a missing value can be diagnosed
/// from a text file instead of a screenshot.
/// </summary>
public sealed class HardwareMonitorService : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1.5);
    private const double BytesPerGb = 1024d * 1024d * 1024d;
    private const double MbPerGb = 1024d;

    private static readonly string[] CpuTempNames =
    {
        "CPU Package", "Core (Tctl/Tdie)", "Core (Tctl)", "Tctl/Tdie", "Package", "Core Max", "Core Average"
    };

    private static readonly string[] GpuTempNames = { "GPU Core", "GPU Temperature", "GPU Hot Spot" };

    // Sets of (used, total, free) sensor names, tried in order. Values are reported in MB.
    private static readonly (string Used, string Total, string Free)[] VramSensorSets =
    {
        ("GPU Memory Used", "GPU Memory Total", "GPU Memory Free"),
        ("D3D Dedicated Memory Used", "D3D Dedicated Memory Total", "D3D Dedicated Memory Free"),
    };

    public static string ReportPath { get; } = Path.Combine(SettingsService.Directory, "sensors.txt");

    private readonly CancellationTokenSource _cts = new();
    private readonly List<Computer> _computers = new();
    private Task? _loop;
    private IHardware? _cpu;
    private IHardware? _gpu;
    private ISensor? _cpuTemp;
    private ISensor? _gpuTemp;
    private ISensor? _vramUsed;
    private ISensor? _vramTotal;
    private ISensor? _vramFree;
    // Extra readings for the detailed style; resolved once after the sensors open.
    private ISensor? _cpuLoad, _cpuPower, _cpuClock;
    private ISensor? _gpuLoad, _gpuPower, _gpuClock;
    private string _cpuReason = "CPU temperature sensor not found";
    private string _gpuReason = "GPU temperature sensor not found";
    private bool _pollErrorLogged;
    private bool _disposed;

    /// <summary>Raised on a background thread after each poll.</summary>
    public event Action<HardwareSnapshot>? SnapshotReady;

    public void Start()
    {
        _loop ??= Task.Run(() => RunAsync(_cts.Token));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        StringBuilder? report = OpenSensors();

        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                try
                {
                    var snapshot = Poll();
                    if (report is not null)
                    {
                        WriteReport(report, snapshot);
                        report = null;
                    }
                    SnapshotReady?.Invoke(snapshot);
                }
                catch (Exception ex)
                {
                    if (!_pollErrorLogged)
                    {
                        Log.Error("Sensor poll failed", ex);
                        _pollErrorLogged = true;
                    }
                }
            }
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    // ---------------------------------------------------------------- setup

    /// <summary>
    /// Opens CPU and GPU sensors in separate <see cref="Computer"/> instances, so a failure in one
    /// (for example a missing CPU driver) cannot take the other down with it.
    /// </summary>
    private StringBuilder OpenSensors()
    {
        bool elevated = IsElevated();
        bool pawnIo = IsPawnIoInstalled();

        var report = new StringBuilder();
        report.AppendLine($"Big Eye sensor report, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        report.AppendLine($"Windows:          {Environment.OSVersion.Version}");
        report.AppendLine($"Administrator:    {(elevated ? "yes" : "no")}");
        report.AppendLine($"PawnIO driver:    {(pawnIo ? "installed" : "not found")}");
        report.AppendLine($"LibreHardwareMonitorLib: {typeof(Computer).Assembly.GetName().Version}");
        report.AppendLine();

        var cpuComputer = OpenGroup("CPU", c => c.IsCpuEnabled = true, report);
        var gpuComputer = OpenGroup("GPU", c => c.IsGpuEnabled = true, report);

        _cpu = cpuComputer?.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);

        var gpus = gpuComputer?.Hardware
            .Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
            .ToList() ?? new List<IHardware>();
        foreach (var gpu in gpus)
            UpdateHardware(gpu);
        _gpu = gpus.OrderByDescending(GpuScore).FirstOrDefault();

        if (_cpu is not null)
        {
            _cpuLoad = FindSensor(_cpu, SensorType.Load, "CPU Total");
            _cpuPower = FindSensor(_cpu, SensorType.Power, "Package", "CPU Package");
            _cpuClock = FindSensor(_cpu, SensorType.Clock, "Cores (Average)");
        }
        if (_gpu is not null)
        {
            _gpuLoad = FindSensor(_gpu, SensorType.Load, "GPU Core");
            _gpuPower = FindSensor(_gpu, SensorType.Power, "GPU Package", "GPU Power", "GPU Core");
            _gpuClock = FindSensor(_gpu, SensorType.Clock, "GPU Core");
        }

        _cpuReason = (elevated, pawnIo, _cpu) switch
        {
            (false, _, _) => "Run as administrator to read CPU temperature",
            (_, _, null) => "CPU sensors could not be opened (see sensors.txt)",
            (_, false, _) => "Install the PawnIO driver to read CPU temperature",
            _ => "CPU temperature sensor not found (see sensors.txt)"
        };
        _gpuReason = _gpu is null
            ? "No supported GPU found (see sensors.txt)"
            : "GPU temperature sensor not found (see sensors.txt)";

        return report;
    }

    /// <summary>
    /// Ranks GPUs so the discrete card wins over integrated graphics, whatever the vendor.
    /// An integrated GPU (for example the Radeon inside a Ryzen 7000) reports no temperature
    /// and only a small slice of memory, so: temperature sensor first, then dedicated memory size.
    /// </summary>
    private static double GpuScore(IHardware gpu)
    {
        double score = 0;
        if (AllSensors(gpu).Any(s => s.SensorType == SensorType.Temperature))
            score += 1_000_000;

        var totalMb = FindSensor(gpu, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total")?.Value;
        score += Valid(totalMb) ?? 0;
        return score;
    }

    private Computer? OpenGroup(string name, Action<Computer> enable, StringBuilder report)
    {
        var computer = new Computer();
        enable(computer);
        try
        {
            computer.Open();
            _computers.Add(computer);
            return computer;
        }
        catch (Exception ex)
        {
            Log.Error($"Could not open {name} sensors", ex);
            report.AppendLine($"{name} sensors failed to open: {ex.GetType().Name}: {ex.Message}");
            report.AppendLine();
            try { computer.Close(); } catch { /* already broken */ }
            return null;
        }
    }

    private void WriteReport(StringBuilder report, HardwareSnapshot first)
    {
        try
        {
            report.AppendLine($"Selected CPU:       {_cpu?.Name ?? "none"}");
            report.AppendLine($"  temperature:      {_cpuTemp?.Name ?? "none"} -> {Format(first.CpuTempC)}");
            report.AppendLine($"Selected GPU:       {_gpu?.Name ?? "none"}");
            report.AppendLine($"  temperature:      {_gpuTemp?.Name ?? "none"} -> {Format(first.GpuTempC)}");
            report.AppendLine($"  VRAM used/total:  {_vramUsed?.Name ?? "none"} / {_vramTotal?.Name ?? _vramFree?.Name ?? "none"}");
            report.AppendLine();
            report.AppendLine("All hardware and sensors:");

            foreach (var computer in _computers)
            {
                foreach (var hardware in computer.Hardware)
                {
                    UpdateHardware(hardware);
                    DumpHardware(hardware, report, 1);
                }
            }
            if (_computers.Count == 0)
                report.AppendLine("  (nothing could be opened)");

            Directory.CreateDirectory(SettingsService.Directory);
            File.WriteAllText(ReportPath, report.ToString());
        }
        catch (Exception ex)
        {
            Log.Error("Could not write sensors.txt", ex);
        }
    }

    private static void DumpHardware(IHardware hardware, StringBuilder sb, int depth)
    {
        var indent = new string(' ', depth * 2);
        sb.AppendLine($"{indent}[{hardware.HardwareType}] {hardware.Name}");
        foreach (var sensor in hardware.Sensors.OrderBy(s => s.SensorType).ThenBy(s => s.Index))
            sb.AppendLine($"{indent}  {sensor.SensorType,-12} {sensor.Name,-34} {Format(sensor.Value)}");
        foreach (var sub in hardware.SubHardware)
            DumpHardware(sub, sb, depth + 1);
    }

    private static string Format(float? value) =>
        value is float v ? v.ToString("0.##", CultureInfo.InvariantCulture) : "no value";

    // ---------------------------------------------------------------- polling

    private HardwareSnapshot Poll()
    {
        var (ramUsed, ramTotal) = ReadSystemRam();

        float? cpuTemp = null, gpuTemp = null;
        float? cpuLoad = null, cpuPower = null, cpuClock = null;
        float? gpuLoad = null, gpuPower = null, gpuClock = null;
        double? vramUsed = null, vramTotal = null;
        string? vramNote = null;

        if (_cpu is not null)
        {
            UpdateHardware(_cpu);
            _cpuTemp ??= FindSensor(_cpu, SensorType.Temperature, CpuTempNames);
            cpuTemp = Valid(_cpuTemp?.Value) ?? MaxTemperature(_cpu);
            cpuLoad = NonNegative(_cpuLoad?.Value);
            cpuPower = Valid(_cpuPower?.Value);
            cpuClock = Valid(_cpuClock?.Value) ?? AverageCoreClock(_cpu);
        }

        if (_gpu is not null)
        {
            UpdateHardware(_gpu);
            _gpuTemp ??= FindSensor(_gpu, SensorType.Temperature, GpuTempNames)
                         ?? AllSensors(_gpu).FirstOrDefault(s => s.SensorType == SensorType.Temperature);
            gpuTemp = Valid(_gpuTemp?.Value);
            gpuLoad = NonNegative(_gpuLoad?.Value);
            gpuPower = Valid(_gpuPower?.Value);
            gpuClock = Valid(_gpuClock?.Value);

            if (_vramUsed is null)
                ResolveVramSensors(_gpu);

            // 0 MB used or free is a real reading here, not a missing one.
            var used = NonNegative(_vramUsed?.Value);
            var total = Valid(_vramTotal?.Value);
            var free = NonNegative(_vramFree?.Value);
            if (total is null && used is not null && free is not null)
                total = used + free;

            vramUsed = used / MbPerGb;
            vramTotal = total / MbPerGb;
            if (vramUsed is null)
                vramNote = "VRAM sensor not found (see sensors.txt)";
        }
        else
        {
            vramNote = _gpuReason;
        }

        return new HardwareSnapshot(
            ramUsed, ramTotal, vramUsed, vramTotal, cpuTemp, gpuTemp,
            VramNote: vramNote,
            CpuNote: cpuTemp is null ? _cpuReason : null,
            GpuNote: gpuTemp is null ? _gpuReason : null,
            CpuLoadPercent: cpuLoad, CpuPowerW: cpuPower, CpuClockMhz: cpuClock,
            GpuLoadPercent: gpuLoad, GpuPowerW: gpuPower, GpuClockMhz: gpuClock);
    }

    /// <summary>Fallback for CPUs without a "Cores (Average)" sensor: the mean of the per-core clocks.</summary>
    private static float? AverageCoreClock(IHardware cpu)
    {
        float sum = 0;
        int count = 0;
        foreach (var sensor in cpu.Sensors)
        {
            if (sensor.SensorType == SensorType.Clock
                && sensor.Name.StartsWith("Core #", StringComparison.Ordinal)
                && !sensor.Name.Contains("Effective", StringComparison.Ordinal)
                && Valid(sensor.Value) is float v)
            {
                sum += v;
                count++;
            }
        }
        return count > 0 ? sum / count : null;
    }

    private void ResolveVramSensors(IHardware gpu)
    {
        foreach (var (usedName, totalName, freeName) in VramSensorSets)
        {
            var used = FindSensor(gpu, SensorType.SmallData, usedName);
            if (used is null)
                continue;

            var total = FindSensor(gpu, SensorType.SmallData, totalName);
            var free = FindSensor(gpu, SensorType.SmallData, freeName);
            if (total is not null || free is not null || _vramUsed is null)
            {
                _vramUsed = used;
                _vramTotal = total;
                _vramFree = free;
            }
            if (total is not null || free is not null)
                return;
        }
    }

    private static (double Used, double Total) ReadSystemRam()
    {
        var status = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        if (!NativeMethods.GlobalMemoryStatusEx(ref status))
            return (0, 0);

        double total = status.ullTotalPhys / BytesPerGb;
        double used = (status.ullTotalPhys - status.ullAvailPhys) / BytesPerGb;
        return (used, total);
    }

    // ---------------------------------------------------------------- helpers

    private static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// LibreHardwareMonitorLib 0.9.5+ reads CPU sensors through the PawnIO driver, which is installed
    /// separately. Without it the CPU temperature sensors stay empty.
    /// </summary>
    private static bool IsPawnIoInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    private static void UpdateHardware(IHardware hardware)
    {
        hardware.Update();
        foreach (var sub in hardware.SubHardware)
            sub.Update();
    }

    private static IEnumerable<ISensor> AllSensors(IHardware hardware) =>
        hardware.Sensors.Concat(hardware.SubHardware.SelectMany(s => s.Sensors));

    private static ISensor? FindSensor(IHardware hardware, SensorType type, params string[] names)
    {
        var candidates = AllSensors(hardware).Where(s => s.SensorType == type).ToList();
        foreach (var name in names)
        {
            var match = candidates.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                return match;
        }
        return null;
    }

    private static float? MaxTemperature(IHardware hardware)
    {
        float? max = null;
        foreach (var sensor in AllSensors(hardware))
        {
            if (sensor.SensorType == SensorType.Temperature && Valid(sensor.Value) is float v && (max is null || v > max))
                max = v;
        }
        return max;
    }

    private static float? Valid(float? value) =>
        value is float v && !float.IsNaN(v) && !float.IsInfinity(v) && v > 0 ? v : null;

    private static float? NonNegative(float? value) =>
        value is float v && !float.IsNaN(v) && !float.IsInfinity(v) && v >= 0 ? v : null;

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _cts.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
            // Loop faulted or was cancelled; nothing else to do.
        }

        foreach (var computer in _computers)
        {
            try
            {
                computer.Close();
            }
            catch (Exception ex)
            {
                Log.Error("Failed to close LibreHardwareMonitor", ex);
            }
        }
        _cts.Dispose();
    }
}
