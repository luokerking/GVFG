using System.IO;
using Gvfg.App.Services;

namespace Gvfg.App.Infrastructure;

/// <summary>
/// Tiny append-only diagnostic log. It contains lifecycle and error messages only -
/// never audio, device content, or anything typed by the user.
/// </summary>
public static class AppLog
{
    private static readonly object Gate = new();
    private static readonly Lazy<string> LazyPath = new(() =>
    {
        string? overridePath = Environment.GetEnvironmentVariable("GVFG_LOG_FILE");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        return Path.Combine(new SettingsService().DirectoryPath, "gvfg.log");
    });

    public static string FilePath => LazyPath.Value;

    public static void Info(string message) => Write("INFO", message, null);

    public static void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private static void Write(string level, string message, Exception? exception)
    {
        try
        {
            lock (Gate)
            {
                string path = FilePath;
                string? directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
                if (exception is not null)
                {
                    line += Environment.NewLine + exception;
                }

                File.AppendAllText(path, line + Environment.NewLine);
            }
        }
        catch
        {
            // Diagnostics must never take down the app.
        }
    }
}
