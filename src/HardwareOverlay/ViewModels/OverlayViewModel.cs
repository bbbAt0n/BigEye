using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using HardwareOverlay.Models;

namespace HardwareOverlay.ViewModels;

/// <summary>
/// Formatted values for both styles. The minimal style uses Value/Unit/Percent; the detailed style
/// also uses Badge (usage or load), Footnote (free memory, power, clock) and History (graph).
/// </summary>
public sealed class OverlayViewModel : INotifyPropertyChanged
{
    /// <summary>Graph length: 40 samples at the 1.5 s poll interval is one minute.</summary>
    public const int HistoryLength = 40;

    private const string Placeholder = "—";

    // Temperature bar/graph scale: 25 °C is empty, 100 °C is full.
    private const double TempMin = 25;
    private const double TempMax = 100;

    // Ryzen 7000 and recent Intel CPUs run warm by design (they boost until close to 95 °C),
    // so the CPU only turns amber at 80 °C and red at 90 °C.
    private static readonly TempScale CpuScale = new(WarmAt: 80, HotAt: 90);
    private static readonly TempScale GpuScale = new(WarmAt: 65, HotAt: 82);

    private static readonly Brush ValueBrush = MakeBrush("#F5FFFFFF");
    private static readonly Brush IdleBrush = MakeBrush("#40FFFFFF");
    private static readonly Brush CoolBrush = MakeBrush("#4FD8A0");
    private static readonly Brush WarmBrush = MakeBrush("#FFC65C");
    private static readonly Brush HotBrush = MakeBrush("#FF6B6B");

    private readonly Queue<double> _ramHistory = new();
    private readonly Queue<double> _vramHistory = new();
    private readonly Queue<double> _cpuHistory = new();
    private readonly Queue<double> _gpuHistory = new();

    private string _ramValue = Placeholder, _ramUnit = "", _ramBadge = "", _ramFootnote = "";
    private double _ramPercent;
    private IReadOnlyList<double> _ramHistoryView = Array.Empty<double>();

    private string _vramValue = Placeholder, _vramUnit = "", _vramBadge = "", _vramFootnote = "";
    private double _vramPercent;
    private string? _vramNote;
    private IReadOnlyList<double> _vramHistoryView = Array.Empty<double>();

    private string _cpuValue = Placeholder, _cpuUnit = "", _cpuBadge = "", _cpuFootnote = "";
    private double _cpuPercent;
    private Brush _cpuAccent = IdleBrush, _cpuValueBrush = ValueBrush;
    private string? _cpuNote;
    private IReadOnlyList<double> _cpuHistoryView = Array.Empty<double>();

    private string _gpuValue = Placeholder, _gpuUnit = "", _gpuBadge = "", _gpuFootnote = "";
    private double _gpuPercent;
    private Brush _gpuAccent = IdleBrush, _gpuValueBrush = ValueBrush;
    private string? _gpuNote;
    private IReadOnlyList<double> _gpuHistoryView = Array.Empty<double>();

    private bool _isVertical;

    // Mascot mood, with a little hysteresis so it doesn't flip back and forth at a threshold.
    private const double SleepyBelowLoad = 12;
    private const double BusyFromLoad = 60;
    private const int MoodSamplesToSwitch = 3;          // ~4.5 s at the 1.5 s poll interval
    private MascotMood _mascotMood = MascotMood.Calm;
    private MascotMood _pendingMood = MascotMood.Calm;
    private int _pendingCount;

    public event PropertyChangedEventHandler? PropertyChanged;

    public MascotMood MascotMood { get => _mascotMood; private set => Set(ref _mascotMood, value); }

    public string RamValue { get => _ramValue; private set => Set(ref _ramValue, value); }
    public string RamUnit { get => _ramUnit; private set => Set(ref _ramUnit, value); }
    public double RamPercent { get => _ramPercent; private set => Set(ref _ramPercent, value); }
    public string RamBadge { get => _ramBadge; private set => Set(ref _ramBadge, value); }
    public string RamFootnote { get => _ramFootnote; private set => Set(ref _ramFootnote, value); }
    public IReadOnlyList<double> RamHistory { get => _ramHistoryView; private set => Set(ref _ramHistoryView, value); }

    public string VramValue { get => _vramValue; private set => Set(ref _vramValue, value); }
    public string VramUnit { get => _vramUnit; private set => Set(ref _vramUnit, value); }
    public double VramPercent { get => _vramPercent; private set => Set(ref _vramPercent, value); }
    public string VramBadge { get => _vramBadge; private set => Set(ref _vramBadge, value); }
    public string VramFootnote { get => _vramFootnote; private set => Set(ref _vramFootnote, value); }
    public string? VramNote { get => _vramNote; private set => Set(ref _vramNote, value); }
    public IReadOnlyList<double> VramHistory { get => _vramHistoryView; private set => Set(ref _vramHistoryView, value); }

    public string CpuValue { get => _cpuValue; private set => Set(ref _cpuValue, value); }
    public string CpuUnit { get => _cpuUnit; private set => Set(ref _cpuUnit, value); }
    public double CpuPercent { get => _cpuPercent; private set => Set(ref _cpuPercent, value); }
    public Brush CpuAccent { get => _cpuAccent; private set => Set(ref _cpuAccent, value); }
    public Brush CpuValueBrush { get => _cpuValueBrush; private set => Set(ref _cpuValueBrush, value); }
    public string CpuBadge { get => _cpuBadge; private set => Set(ref _cpuBadge, value); }
    public string CpuFootnote { get => _cpuFootnote; private set => Set(ref _cpuFootnote, value); }
    public string? CpuNote { get => _cpuNote; private set => Set(ref _cpuNote, value); }
    public IReadOnlyList<double> CpuHistory { get => _cpuHistoryView; private set => Set(ref _cpuHistoryView, value); }

    public string GpuValue { get => _gpuValue; private set => Set(ref _gpuValue, value); }
    public string GpuUnit { get => _gpuUnit; private set => Set(ref _gpuUnit, value); }
    public double GpuPercent { get => _gpuPercent; private set => Set(ref _gpuPercent, value); }
    public Brush GpuAccent { get => _gpuAccent; private set => Set(ref _gpuAccent, value); }
    public Brush GpuValueBrush { get => _gpuValueBrush; private set => Set(ref _gpuValueBrush, value); }
    public string GpuBadge { get => _gpuBadge; private set => Set(ref _gpuBadge, value); }
    public string GpuFootnote { get => _gpuFootnote; private set => Set(ref _gpuFootnote, value); }
    public string? GpuNote { get => _gpuNote; private set => Set(ref _gpuNote, value); }
    public IReadOnlyList<double> GpuHistory { get => _gpuHistoryView; private set => Set(ref _gpuHistoryView, value); }

    public bool IsVertical { get => _isVertical; set => Set(ref _isVertical, value); }

    public void Update(HardwareSnapshot s)
    {
        UpdateRam(s);
        UpdateVram(s);
        UpdateCpu(s);
        UpdateGpu(s);
        UpdateMood(s);
    }

    private void UpdateMood(HardwareSnapshot s)
    {
        bool AtLeast(float? value, double threshold) => value is float v && v >= threshold;

        double load = Math.Max(s.CpuLoadPercent ?? 0, s.GpuLoadPercent ?? 0);
        var mood =
            AtLeast(s.CpuTempC, CpuScale.HotAt) || AtLeast(s.GpuTempC, GpuScale.HotAt) ? MascotMood.Hot :
            AtLeast(s.CpuTempC, CpuScale.WarmAt) || AtLeast(s.GpuTempC, GpuScale.WarmAt) ? MascotMood.Warm :
            load >= BusyFromLoad ? MascotMood.Busy :
            load < SleepyBelowLoad && (s.CpuLoadPercent is not null || s.GpuLoadPercent is not null) ? MascotMood.Sleepy :
            MascotMood.Calm;

        if (mood == MascotMood)
        {
            _pendingCount = 0;
            return;
        }

        // Overheating shows at once; everything else has to hold for a few samples first.
        if (mood == MascotMood.Hot)
        {
            MascotMood = mood;
            _pendingCount = 0;
            return;
        }

        _pendingCount = mood == _pendingMood ? _pendingCount + 1 : 1;
        _pendingMood = mood;
        if (_pendingCount >= MoodSamplesToSwitch)
        {
            MascotMood = mood;
            _pendingCount = 0;
        }
    }

    private void UpdateRam(HardwareSnapshot s)
    {
        if (s.RamTotalGb <= 0)
            return;

        RamValue = Number(s.RamUsedGb);
        RamUnit = $" / {Number(s.RamTotalGb)} GB";
        RamPercent = Percent(s.RamUsedGb, s.RamTotalGb);
        RamBadge = $"{RamPercent:0}% used";
        RamFootnote = $"{Number(s.RamTotalGb - s.RamUsedGb)} GB free";
        RamHistory = Push(_ramHistory, RamPercent);
    }

    private void UpdateVram(HardwareSnapshot s)
    {
        if (s.VramUsedGb is double used && s.VramTotalGb is double total && total > 0)
        {
            VramValue = Number(used);
            VramUnit = $" / {Number(total)} GB";
            VramPercent = Percent(used, total);
            VramBadge = $"{VramPercent:0}% used";
            VramFootnote = $"{Number(total - used)} GB free";
            VramHistory = Push(_vramHistory, VramPercent);
        }
        else if (s.VramUsedGb is double usedOnly)
        {
            VramValue = Number(usedOnly);
            VramUnit = " GB";
            VramPercent = 0;
            VramBadge = "";
            VramFootnote = "Total size unknown";
        }
        else
        {
            VramValue = Placeholder;
            VramUnit = "";
            VramPercent = 0;
            VramBadge = "";
            VramFootnote = s.VramNote ?? "";
        }
        VramNote = s.VramNote;
    }

    private void UpdateCpu(HardwareSnapshot s)
    {
        var t = Temperature(s.CpuTempC, CpuScale);
        CpuValue = t.Value;
        CpuUnit = t.Unit;
        CpuPercent = t.Percent;
        CpuAccent = t.Accent;
        CpuValueBrush = t.ValueBrush;
        CpuNote = s.CpuNote;
        CpuBadge = Load(s.CpuLoadPercent);
        CpuFootnote = s.CpuTempC is null && s.CpuNote is not null
            ? s.CpuNote
            : Join(Watts(s.CpuPowerW), Gigahertz(s.CpuClockMhz));
        if (s.CpuTempC is not null)
            CpuHistory = Push(_cpuHistory, t.Percent);
    }

    private void UpdateGpu(HardwareSnapshot s)
    {
        var t = Temperature(s.GpuTempC, GpuScale);
        GpuValue = t.Value;
        GpuUnit = t.Unit;
        GpuPercent = t.Percent;
        GpuAccent = t.Accent;
        GpuValueBrush = t.ValueBrush;
        GpuNote = s.GpuNote;
        GpuBadge = Load(s.GpuLoadPercent);
        GpuFootnote = s.GpuTempC is null && s.GpuNote is not null
            ? s.GpuNote
            : Join(Watts(s.GpuPowerW), Megahertz(s.GpuClockMhz));
        if (s.GpuTempC is not null)
            GpuHistory = Push(_gpuHistory, t.Percent);
    }

    // ---------------------------------------------------------------- formatting

    private readonly record struct TempScale(double WarmAt, double HotAt);

    private readonly record struct TempView(string Value, string Unit, double Percent, Brush Accent, Brush ValueBrush);

    private static TempView Temperature(float? celsius, TempScale scale)
    {
        if (celsius is not float c)
            return new TempView(Placeholder, "", 0, IdleBrush, ValueBrush);

        var accent = c < scale.WarmAt ? CoolBrush : c < scale.HotAt ? WarmBrush : HotBrush;
        // The number itself only takes the colour once it gets hot, so the card stays calm normally.
        var valueBrush = ReferenceEquals(accent, HotBrush) ? HotBrush : ValueBrush;
        var percent = Math.Clamp((c - TempMin) / (TempMax - TempMin) * 100d, 0d, 100d);
        return new TempView(c.ToString("0", CultureInfo.InvariantCulture), "°C", percent, accent, valueBrush);
    }

    private static string Load(float? percent) =>
        percent is float p ? $"{p.ToString("0", CultureInfo.InvariantCulture)}% load" : "";

    private static string Watts(float? watts) =>
        watts is float w ? $"{w.ToString("0", CultureInfo.InvariantCulture)} W" : "";

    private static string Gigahertz(float? mhz) =>
        mhz is float m ? $"{(m / 1000f).ToString("0.00", CultureInfo.InvariantCulture)} GHz" : "";

    private static string Megahertz(float? mhz) =>
        mhz is float m ? $"{m.ToString("0", CultureInfo.InvariantCulture)} MHz" : "";

    private static string Join(params string[] parts) =>
        string.Join("  ·  ", parts.Where(p => p.Length > 0));

    private static string Number(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private static double Percent(double used, double total) =>
        total <= 0 ? 0 : Math.Round(Math.Clamp(used / total * 100d, 0d, 100d), 1);

    private static double[] Push(Queue<double> history, double value)
    {
        history.Enqueue(value);
        while (history.Count > HistoryLength)
            history.Dequeue();
        return history.ToArray();
    }

    private static Brush MakeBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
