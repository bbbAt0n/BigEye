// Big Eye mascot. Copyright (c) 2026 bbbAt0n. All rights reserved.
// NOT covered by the MIT License: see MASCOT-LICENSE.md. Do not reuse outside Big Eye.

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HardwareOverlay.Models;

namespace HardwareOverlay.Controls;

/// <summary>
/// The animated mascot. <see cref="MascotRenderer"/> draws each frame as shaded pixel art; this control
/// decides the pose. Every mood has a target pose (breathing, head turn, lids, arms, sweat, steam...) and
/// the live pose eases toward it, so moods blend into each other instead of snapping.
/// Runs at 12 frames a second and only while visible: hidden to the tray, Minimal style or mascot
/// switched off all stop the timer.
/// </summary>
public partial class Mascot : UserControl
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(83);
    private const float Tau = MathF.PI * 2;

    public static readonly DependencyProperty MoodProperty = DependencyProperty.Register(
        nameof(Mood), typeof(MascotMood), typeof(Mascot),
        new PropertyMetadata(MascotMood.Calm, (d, _) => ((Mascot)d).OnMoodChanged()));

    public static readonly DependencyProperty TargetHeightProperty = DependencyProperty.Register(
        nameof(TargetHeight), typeof(double), typeof(Mascot),
        new PropertyMetadata(132d, (d, _) => ((Mascot)d).UpdateSize()));

    private readonly MascotRenderer _renderer = new();
    private readonly WriteableBitmap _bitmap;
    private readonly uint[] _pixels = new uint[MascotRenderer.Width * MascotRenderer.Height];
    private readonly DispatcherTimer _timer = new() { Interval = FrameTime };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _random = new();

    private MascotPose _pose;
    private float _lastTime;
    private float _look;            // where the head is heading when looking around
    private float _nextLook;
    private float _nextBlink = 2f;
    private float _blinkStart = -10f;
    private float _waveUntil;
    private bool _shakeFrame;

    public Mascot()
    {
        InitializeComponent();
        _bitmap = new WriteableBitmap(MascotRenderer.Width, MascotRenderer.Height, 96, 96, PixelFormats.Bgra32, null);
        Sprite.Source = _bitmap;

        _pose = Target(MascotMood.Calm, 0, 0, -1);
        _timer.Tick += (_, _) => OnFrame();
        IsVisibleChanged += (_, _) => UpdateRunning();
        Loaded += (_, _) => UpdateSize();
        UpdateSize();
        Draw();
    }

    public MascotMood Mood { get => (MascotMood)GetValue(MoodProperty); set => SetValue(MoodProperty, value); }

    /// <summary>Wanted height in DIPs; the actual height is the nearest whole-pixel scale at or below it.</summary>
    public double TargetHeight { get => (double)GetValue(TargetHeightProperty); set => SetValue(TargetHeightProperty, value); }

    /// <summary>For previews: draws one still frame of a mood at a moment in its animation, without easing.</summary>
    public void ShowStill(MascotMood mood, double seconds, double look = 0.2)
    {
        Mood = mood;
        _pose = Target(mood, (float)seconds, (float)look, -1);
        Draw();
    }

    // ---------------------------------------------------------------- running

    private void UpdateRunning()
    {
        if (IsVisible)
        {
            _lastTime = Now;
            _waveUntil = Now + 2.2f;        // say hello whenever the overlay appears
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void OnMoodChanged()
    {
        if (!_timer.IsEnabled)
        {
            _pose = Target(Mood, Now, _look, -1);
            Draw();
        }
    }

    private float Now => (float)_clock.Elapsed.TotalSeconds;

    private void OnFrame()
    {
        float t = Now;
        float dt = Math.Clamp(t - _lastTime, 0.001f, 0.25f);
        _lastTime = t;

        // Looking around: pick a new direction every few seconds (sometimes straight ahead).
        if (t >= _nextLook)
        {
            _look = _random.NextDouble() < 0.35 ? 0 : (float)(_random.NextDouble() * 0.76 - 0.38);
            _nextLook = t + 2.5f + (float)_random.NextDouble() * 3f;
        }

        // Blinking: sleepy blinks are slow and heavy.
        bool sleepy = Mood == MascotMood.Sleepy;
        if (t >= _nextBlink)
        {
            _blinkStart = t;
            _nextBlink = t + (sleepy ? 5f : 2.5f) + (float)_random.NextDouble() * (sleepy ? 4f : 3.5f);
        }
        float blinkLength = sleepy ? 0.45f : 0.16f;
        float blinkPhase = (t - _blinkStart) / blinkLength;
        float blink = blinkPhase is > 0 and < 1 ? 1 - MathF.Abs(blinkPhase * 2 - 1) : 0;

        var target = Target(Mood, t, _look, _waveUntil);
        Ease(ref _pose, target, dt);
        _pose.LidCover = MathF.Max(_pose.LidCover, MathF.Min(1, blink * 1.6f));

        if (Mood == MascotMood.Hot)
        {
            _shakeFrame = !_shakeFrame;
            _pose.BodyDx = _shakeFrame ? (float)(_random.NextDouble() - 0.5) * 1.1f : 0;
        }
        else
        {
            _pose.BodyDx = 0;
        }

        Draw();
    }

    private void Draw()
    {
        _renderer.Render(_pose, _pixels);
        _bitmap.WritePixels(new Int32Rect(0, 0, MascotRenderer.Width, MascotRenderer.Height),
            _pixels, MascotRenderer.Width * 4, 0);
    }

    // ---------------------------------------------------------------- poses

    /// <summary>The pose a mood is aiming for at time <paramref name="t"/>.</summary>
    private static MascotPose Target(MascotMood mood, float t, float look, float waveUntil)
    {
        float Wave(float hz) => MathF.Sin(Tau * hz * t);

        var p = new MascotPose
        {
            Time = t,
            LeftUpper = 0.13f, LeftFore = 0.05f,
            RightUpper = 0.13f, RightFore = 0.05f,
        };

        switch (mood)
        {
            case MascotMood.Sleepy:
                // Head droops and nods, eyes heavy, slow breathing, z's drifting up.
                p.Breath = Wave(1 / 4.2f);
                p.HeadDy = 1.1f + 0.6f * MathF.Max(0, Wave(1 / 4.2f));
                p.HeadYaw = 0.07f * Wave(1 / 7f);
                p.LookDown = 1.5f;
                p.LidCover = 0.62f + 0.1f * Wave(1 / 4.2f);
                p.LeftUpper = p.RightUpper = 0.07f;
                p.LeftFore = p.RightFore = 0.02f;
                p.Snore = true;
                break;

            case MascotMood.Busy:
                // Eyes wide, scanning side to side, arms swinging with quick breaths.
                p.Breath = Wave(1 / 1.6f);
                p.HeadYaw = 0.45f * Wave(1 / 2.4f);
                p.LidCover = 0.03f;
                float swing = 0.08f * Wave(1.2f);
                p.LeftUpper = 0.15f + swing;
                p.RightUpper = 0.15f - swing;
                p.LeftFore = p.LeftUpper - 0.06f;
                p.RightFore = p.RightUpper - 0.06f;
                break;

            case MascotMood.Warm:
                // Fanning itself with one hand; a sweat drop; a slight flush.
                p.Breath = Wave(1 / 1.9f);
                p.HeadYaw = look * 0.5f;
                p.LidCover = 0.24f;
                p.SweatDrops = 1;
                p.Heat = 0.15f;
                p.RightUpper = 0.8f;
                p.RightFore = MathF.PI - 0.45f + 0.3f * Wave(2.2f);
                break;

            case MascotMood.Hot:
                // Fanning hard, sweating, steam off the head, veins pulsing red (plus a shake, added live).
                p.Breath = Wave(1f);
                p.HeadYaw = 0.18f * Wave(0.7f);
                p.LidCover = 0.36f;
                p.SweatDrops = 2;
                p.Steam = true;
                p.Heat = 0.55f + 0.45f * (0.5f + 0.5f * Wave(1.4f));
                p.RightUpper = 0.85f;
                p.RightFore = MathF.PI - 0.4f + 0.36f * Wave(3.2f);
                p.LeftUpper = 0.2f;
                p.LeftFore = 0.12f;
                break;

            default:
                // Calm: steady breathing, looking around now and then.
                p.Breath = Wave(1 / 2.8f);
                p.HeadYaw = look;
                p.LidCover = 0.2f;
                p.LeftUpper = p.RightUpper = 0.12f + 0.015f * p.Breath;
                break;
        }

        p.HeadDy += 0.35f * p.Breath;

        if (t < waveUntil)
        {
            // Hello: the left hand goes up and waves.
            p.LeftUpper = 0.95f;
            p.LeftFore = MathF.PI - 0.55f + 0.4f * Wave(2.6f);
        }
        return p;
    }

    /// <summary>Moves the live pose toward the target; breathing and particles follow the clock directly.</summary>
    private static void Ease(ref MascotPose pose, in MascotPose target, float dt)
    {
        float Step(float rate) => 1 - MathF.Exp(-dt * rate);
        float head = Step(5), arms = Step(8), lids = Step(7), slow = Step(3);

        pose.Time = target.Time;
        pose.Breath = target.Breath;
        pose.SweatDrops = target.SweatDrops;
        pose.Steam = target.Steam;
        pose.Snore = target.Snore;

        pose.HeadYaw += (target.HeadYaw - pose.HeadYaw) * head;
        pose.HeadDx += (target.HeadDx - pose.HeadDx) * head;
        pose.HeadDy += (target.HeadDy - pose.HeadDy) * head;
        pose.LookDown += (target.LookDown - pose.LookDown) * head;
        pose.LidCover += (target.LidCover - pose.LidCover) * lids;
        pose.LeftUpper += (target.LeftUpper - pose.LeftUpper) * arms;
        pose.LeftFore += (target.LeftFore - pose.LeftFore) * arms;
        pose.RightUpper += (target.RightUpper - pose.RightUpper) * arms;
        pose.RightFore += (target.RightFore - pose.RightFore) * arms;
        pose.Heat += (target.Heat - pose.Heat) * slow;
    }

    // ---------------------------------------------------------------- sizing

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        UpdateSize();
    }

    /// <summary>Whole device pixels per mascot pixel, so every pixel stays a sharp square.</summary>
    private void UpdateSize()
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
        int scale = Math.Max(1, (int)Math.Floor(TargetHeight * dpi / MascotRenderer.Height));
        Sprite.Width = MascotRenderer.Width * scale / dpi;
        Sprite.Height = MascotRenderer.Height * scale / dpi;
    }
}
