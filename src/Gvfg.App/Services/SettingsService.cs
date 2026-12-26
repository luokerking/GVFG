using System.IO;
using System.Text.Json;

namespace Gvfg.App.Services;

/// <summary>Loads and atomically saves the local JSON settings file.</summary>
public sealed class SettingsService
{
    private static readonly Lazy<string> DefaultDirectory = new(ResolveDefaultDirectory);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly object _saveGate = new();

    public SettingsService(string? directory = null)
    {
        string? overrideDirectory = Environment.GetEnvironmentVariable("GVFG_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            DirectoryPath = directory;
        }
        else if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            DirectoryPath = overrideDirectory;
        }
        else
        {
            DirectoryPath = DefaultDirectory.Value;
        }

        FilePath = Path.Combine(DirectoryPath, "settings.json");
    }

    public string DirectoryPath { get; }

    public string FilePath { get; }

    public string? LastError { get; private set; }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(FilePath);
            AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            return loaded ?? new AppSettings();
        }
        catch (Exception exception)
        {
            LastError = exception.Message;
            return new AppSettings();
        }
    }

    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_saveGate)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                string tempPath = FilePath + ".tmp";
                string json = JsonSerializer.Serialize(settings, JsonOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, FilePath, overwrite: true);
                LastError = null;
                return true;
            }
            catch (Exception exception)
            {
                LastError = exception.Message;
                return false;
            }
        }
    }

    /// <summary>
    /// Normally settings live in %APPDATA%\GVFG. Some locked-down or sandboxed Windows
    /// sessions block writes there, so fall back to other per-user or next-to-exe locations
    /// that can actually be written. The Settings page shows whichever directory was chosen.
    /// </summary>
    private static string ResolveDefaultDirectory()
    {
        List<string> candidates = [];

        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(roaming))
        {
            candidates.Add(Path.Combine(roaming, "GVFG"));
        }

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local))
        {
            candidates.Add(Path.Combine(local, "GVFG"));
        }

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "Data"));

        string temp = Path.GetTempPath();
        if (!string.IsNullOrWhiteSpace(temp))
        {
            candidates.Add(Path.Combine(temp, "GVFG"));
        }

        foreach (string candidate in candidates)
        {
            if (IsDirectoryWritable(candidate))
            {
                return candidate;
            }
        }

        // Nothing was writable; keep the conventional path so callers still get a
        // meaningful SettingsLocationText and Save/Load simply fail gracefully.
        return candidates.Count > 0 ? candidates[0] : Path.Combine(AppContext.BaseDirectory, "Data");
    }

    private static bool IsDirectoryWritable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string probe = Path.Combine(directory, $".write-test-{Environment.ProcessId}-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
