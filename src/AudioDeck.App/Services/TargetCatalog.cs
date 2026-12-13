using AudioDeck.Core.Audio;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Mixer;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.Services;

/// <summary>An entry of a picker (app, group, device or profile).</summary>
public sealed record PickerOption(string Key, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Builds the lists offered by the macro and profile editors.</summary>
public sealed class TargetCatalog
{
    private readonly AppSettings _settings;
    private readonly ChannelRegistry _registry;
    private readonly IAudioDeviceService _devices;

    public TargetCatalog(AppSettings settings, ChannelRegistry registry, IAudioDeviceService devices)
    {
        _settings = settings;
        _registry = registry;
        _devices = devices;
    }

    /// <summary>Groups + every app AudioDeck knows (running, pinned, ordered, already used in macros/profiles).</summary>
    public List<PickerOption> AppTargets(bool includeGroups = true)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in _registry.Channels)
        {
            names[c.Key.Value] = c.IsSystemSounds ? Loc.Get("Channel.SystemSounds") : c.DisplayName;
        }

        foreach (var p in _settings.Mixer.Pinned)
        {
            names.TryAdd(p.Key, p.DisplayName);
        }

        var extra = _settings.Mixer.Order
            .Concat(_settings.Macros.SelectMany(m => m.Actions).Where(a => MacroAction.NeedsAppTarget(a.Type)).Select(a => a.Target ?? string.Empty))
            .Concat(_settings.Profiles.SelectMany(p => p.Rules).Select(r => r.Target));
        foreach (var key in extra)
        {
            if (!string.IsNullOrWhiteSpace(key) && !key.StartsWith('@'))
            {
                names.TryAdd(key, AppIdentity.ResolveDisplayName(new AppKey(key), null, null, null));
            }
        }

        var list = new List<PickerOption>();
        if (includeGroups)
        {
            list.Add(new PickerOption(MacroTargets.Game, Loc.Get("Target.Game")));
            list.Add(new PickerOption(MacroTargets.Browser, Loc.Get("Target.Browser")));
        }

        list.AddRange(names.Where(kv => kv.Key != AppKey.SystemSounds.Value)
            .OrderBy(kv => kv.Value, StringComparer.CurrentCultureIgnoreCase)
            .Select(kv => new PickerOption(kv.Key, $"{kv.Value}  ·  {kv.Key}")));
        return list;
    }

    /// <summary>Every running executable (for profile auto-activation: the app need not play audio).</summary>
    public List<PickerOption> RunningApps()
    {
        var known = AppTargets(includeGroups: false).ToDictionary(o => o.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var exe in ProfileService.RunningExecutables())
        {
            known.TryAdd(exe, new PickerOption(exe, exe));
        }

        return known.Values.OrderBy(o => o.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public List<PickerOption> OutputDevices() =>
        _devices.Devices.Where(d => d.Flow == DeviceFlow.Output).Select(d => new PickerOption(d.Id, d.Name)).ToList();

    public List<PickerOption> Profiles() =>
        _settings.Profiles.Select(p => new PickerOption(p.Id.ToString(), p.Name)).ToList();

    /// <summary>Friendly label for a stored target key (used in summaries).</summary>
    public string LabelFor(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return "?";
        }

        if (key == MacroTargets.Game)
        {
            return Loc.Get("Target.Game");
        }

        if (key == MacroTargets.Browser)
        {
            return Loc.Get("Target.Browser");
        }

        var channel = _registry.Find(new AppKey(key));
        if (channel is not null)
        {
            return channel.IsSystemSounds ? Loc.Get("Channel.SystemSounds") : channel.DisplayName;
        }

        return _settings.Mixer.Pinned.FirstOrDefault(p => p.Key == key)?.DisplayName
               ?? AppIdentity.ResolveDisplayName(new AppKey(key), null, null, null);
    }
}
