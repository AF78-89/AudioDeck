using System.Text.Json;
using AudioDeck.Core.Diagnostics;

namespace AudioDeck.Core.Settings;

/// <summary>
/// Loads and saves <see cref="AppSettings"/> atomically. A corrupt file never crashes the
/// app: it is kept as a timestamped backup for support and defaults are used instead.
/// </summary>
public sealed class SettingsStore
{
    private readonly string _path;
    private readonly Lock _gate = new();

    public SettingsStore(string path) => _path = path;

    public string FilePath => _path;

    public AppSettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path))
            {
                return new AppSettings().Normalize();
            }

            try
            {
                var json = File.ReadAllText(_path);
                var settings = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings);
                return (settings ?? new AppSettings()).Normalize();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                Log.Warn($"Settings file unreadable, using defaults: {ex.Message}");
                TryBackupCorruptFile();
                return new AppSettings().Normalize();
            }
        }
    }

    /// <summary>Writes to a temp file then swaps it in, so a crash mid-write cannot truncate settings.</summary>
    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            var temp = _path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var json = JsonSerializer.Serialize(settings.Normalize(), SettingsJsonContext.Default.AppSettings);
                File.WriteAllText(temp, json);
                File.Move(temp, _path, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Error("Could not save settings", ex);
                try
                {
                    File.Delete(temp);
                }
                catch (IOException)
                {
                    // Best effort.
                }

                return false;
            }
        }
    }

    /// <summary>Writes a copy of the settings to a user-chosen file.</summary>
    public static void ExportTo(string path, AppSettings settings) =>
        File.WriteAllText(path, JsonSerializer.Serialize(settings, SettingsJsonContext.Default.AppSettings));

    /// <summary>Reads settings exported by <see cref="ExportTo"/>.</summary>
    /// <exception cref="InvalidDataException">The file is not valid AudioDeck settings.</exception>
    public static AppSettings ImportFrom(string path)
    {
        try
        {
            var settings = JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.AppSettings)
                           ?? throw new InvalidDataException("Empty settings file.");
            return settings.Normalize();
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Not an AudioDeck settings file.", ex);
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            var backup = $"{_path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(_path, backup, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not back up corrupt settings: {ex.Message}");
        }
    }
}
