// Big Eye mascot preview. Copyright (c) 2026 bbbAt0n. All rights reserved.
// NOT covered by the MIT License: see MASCOT-LICENSE.md. Do not reuse outside Big Eye.

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HardwareOverlay.Controls;
using HardwareOverlay.Models;

namespace MascotPreview;

/// <summary>
/// Draws the mascot onto the overlay's card colour and saves PNGs: every mood, a strip of animation
/// frames per mood, and one large still. It renders only the control itself, off screen: nothing else
/// on the computer is captured.
/// </summary>
public static class Program
{
    private static readonly Brush Card = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16));
    private static readonly Brush LabelBrush = new SolidColorBrush(Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF));

    [STAThread]
    public static int Main(string[] args)
    {
        // Needed so the control's XAML can be loaded from the HardwareOverlay assembly.
        _ = new Application();

        var outDir = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "out");
        Directory.CreateDirectory(outDir);

        // Every mood, mid-animation.
        var moods = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var mood in Enum.GetValues<MascotMood>())
            moods.Children.Add(Labelled(Still(mood, 1.3, 132), mood.ToString()));
        Save(Wrap(moods), Path.Combine(outDir, "moods.png"), scale: 3);

        // Animation strips: six frames a quarter second apart for each mood, plus head turns.
        var strips = new StackPanel();
        foreach (var mood in Enum.GetValues<MascotMood>())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = mood.ToString(), Foreground = LabelBrush, FontSize = 10, Width = 48, VerticalAlignment = VerticalAlignment.Center });
            for (int f = 0; f < 6; f++)
                row.Children.Add(Still(mood, 0.6 + f * 0.25, 132));
            strips.Children.Add(row);
        }
        var turns = new StackPanel { Orientation = Orientation.Horizontal };
        turns.Children.Add(new TextBlock { Text = "Turn", Foreground = LabelBrush, FontSize = 10, Width = 48, VerticalAlignment = VerticalAlignment.Center });
        foreach (var look in new[] { -0.45, -0.25, 0.0, 0.25, 0.45 })
            turns.Children.Add(Still(MascotMood.Calm, 1.3, 132, look));
        strips.Children.Add(turns);
        Save(Wrap(strips), Path.Combine(outDir, "frames.png"), scale: 2);

        // One large still to judge the shading.
        Save(Wrap(Still(MascotMood.Calm, 1.3, 528, 0.2)), Path.Combine(outDir, "large.png"), scale: 1);

        Console.WriteLine($"Saved to {outDir}");
        return 0;
    }

    private static Mascot Still(MascotMood mood, double seconds, double height, double look = 0.2)
    {
        var mascot = new Mascot { TargetHeight = height, Margin = new Thickness(6) };
        mascot.ShowStill(mood, seconds, look);
        return mascot;
    }

    private static UIElement Labelled(UIElement content, string label)
    {
        var cell = new StackPanel { Margin = new Thickness(6) };
        cell.Children.Add(content);
        cell.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = LabelBrush,
            FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        });
        return cell;
    }

    private static Border Wrap(UIElement content) => new()
    {
        Background = Card,
        Padding = new Thickness(8),
        Child = content
    };

    private static void Save(FrameworkElement element, string path, double scale)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();

        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(element.ActualWidth * scale),
            (int)Math.Ceiling(element.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
