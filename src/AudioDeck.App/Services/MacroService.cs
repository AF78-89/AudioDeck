using AudioDeck.App.Infrastructure;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.Services;

/// <summary>
/// Owns macro hotkeys: registers enabled macros (and profile shortcuts), runs them when pressed and
/// shows the overlay. Conflicting combinations (same keys twice) are not registered and are flagged
/// in the editor; combinations taken by other apps are flagged as unavailable.
/// </summary>
public sealed class MacroService : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly HotkeyService _hotkeys;
    private readonly IMixerControl _mixer;
    private readonly ProfileService _profiles;
    private readonly OverlayService _overlay;

    public MacroService(AppSettings settings, HotkeyService hotkeys, IMixerControl mixer, ProfileService profiles, OverlayService overlay)
    {
        _settings = settings;
        _hotkeys = hotkeys;
        _mixer = mixer;
        _profiles = profiles;
        _overlay = overlay;
        _hotkeys.Pressed += (_, id) => OnPressed(id);
        _profiles.ProfilesChanged += (_, _) => Reload();
    }

    /// <summary>Raised after every reload (editor states, channel shortcut labels).</summary>
    public event EventHandler? Changed;

    public IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> Conflicts { get; private set; } = new Dictionary<Guid, IReadOnlyList<Guid>>();

    public IReadOnlySet<Guid> Unavailable { get; private set; } = new HashSet<Guid>();

    public void Reload()
    {
        var all = _settings.Macros.Select(m => (m.Id, m.Enabled, m.Hotkey))
            .Concat(_settings.Profiles.Select(p => (p.Id, Enabled: true, p.Hotkey)))
            .ToList();
        Conflicts = HotkeyConflicts.Find(all);
        Unavailable = _hotkeys.Apply(all.Where(b => b.Enabled && !b.Hotkey.IsEmpty && !Conflicts.ContainsKey(b.Id)).Select(b => (b.Id, b.Hotkey)));
        Log.Info($"Hotkeys: {all.Count(b => b.Enabled && !b.Hotkey.IsEmpty)} configured, {Conflicts.Count} in conflict, {Unavailable.Count} unavailable.");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Runs a macro now (also used by the editor's "Test" button).</summary>
    public void Run(MacroDefinition macro)
    {
        var feedback = MacroExecutor.Execute(macro, _mixer, Loc.Get("Channel.Master"), Loc.Get("Overlay.Microphone"), Loc.Get("Overlay.AllApps"));
        if (feedback is not null)
        {
            _overlay.Show(feedback);
        }
    }

    /// <summary>Shortcut labels of enabled macros acting on this app (shown on channel strips).</summary>
    public string? ShortcutsFor(AppKey key)
    {
        var labels = _settings.Macros
            .Where(m => m.Enabled && !m.Hotkey.IsEmpty && !Conflicts.ContainsKey(m.Id) && !Unavailable.Contains(m.Id))
            .Where(m => m.Actions.Any(a => MacroAction.NeedsAppTarget(a.Type) && string.Equals(a.Target, key.Value, StringComparison.OrdinalIgnoreCase)))
            .Select(m => KeyNames.Format(m.Hotkey))
            .Distinct()
            .Take(3)
            .ToList();
        return labels.Count == 0 ? null : string.Join("  ·  ", labels);
    }

    private void OnPressed(Guid id)
    {
        var macro = _settings.Macros.FirstOrDefault(m => m.Id == id);
        if (macro is not null)
        {
            Run(macro);
            return;
        }

        if (_profiles.Activate(id) is { } name)
        {
            _overlay.Show(new MacroFeedback(FeedbackKind.Profile, name, null, null, false));
        }
    }
}
