using System.IO;
using System.Text.Json;

namespace Gvfg.App.Services;

/// <summary>Loads and atomically saves the local JSON settings file.</summary>
public sealed class SettingsService
{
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
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            DirectoryPath = Path.Combine(appData, "GVFG");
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
}
