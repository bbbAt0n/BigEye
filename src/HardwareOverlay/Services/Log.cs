using System.IO;

namespace HardwareOverlay.Services;

/// <summary>Appends errors to %LOCALAPPDATA%\HardwareOverlay\error.log. Never throws.</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string FilePath { get; } = Path.Combine(SettingsService.Directory, "error.log");

    public static void Error(string message, Exception? ex = null)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsService.Directory);
                var detail = ex is null ? "" : $": {ex}";
                File.AppendAllText(FilePath, $"[{DateTime.Now:O}] {message}{detail}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never crash the overlay.
        }
    }
}
