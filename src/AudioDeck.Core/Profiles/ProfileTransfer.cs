using System.Text.Json;
using AudioDeck.Core.Settings;

namespace AudioDeck.Core.Profiles;

/// <summary>Export/import of profiles as JSON files (sharing between PCs or with friends).</summary>
public static class ProfileTransfer
{
    public static void Export(string path, IEnumerable<AudioProfile> profiles)
    {
        var json = JsonSerializer.Serialize(profiles.ToList(), SettingsJsonContext.Default.ListAudioProfile);
        File.WriteAllText(path, json);
    }

    /// <summary>Imported profiles get new ids and no hotkeys (to avoid clashes with existing ones).</summary>
    /// <exception cref="InvalidDataException">The file is not a valid AudioDeck profile export.</exception>
    public static List<AudioProfile> Import(string path)
    {
        try
        {
            var profiles = JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.ListAudioProfile) ?? [];
            var wrapper = new AppSettings { Profiles = profiles, DefaultsSeeded = true }.Normalize();
            foreach (var p in wrapper.Profiles)
            {
                p.Id = Guid.NewGuid();
                p.Hotkey = new Macros.HotkeyBinding();
            }

            return wrapper.Profiles;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Not an AudioDeck profile file.", ex);
        }
    }
}
