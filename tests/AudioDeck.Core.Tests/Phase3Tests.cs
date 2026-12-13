using AudioDeck.Core.Audio;
using AudioDeck.Core.Games;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Profiles;
using AudioDeck.Core.Settings;

namespace AudioDeck.Core.Tests;

internal sealed class FakeMixer : IMixerControl
{
    public Dictionary<string, (float Volume, bool Muted)> Apps { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Games { get; } = new(StringComparer.OrdinalIgnoreCase);

    public float? MasterVolume { get; set; } = 0.5f;

    public bool? MasterMuted { get; set; } = false;

    public bool? MicrophoneMuted { get; set; } = false;

    public Guid? ActivatedProfile { get; private set; }

    public IReadOnlyCollection<string> LiveApps => Apps.Keys.ToList();

    public float? GetVolume(string app) => Apps.TryGetValue(app, out var a) ? a.Volume : null;

    public bool? IsMuted(string app) => Apps.TryGetValue(app, out var a) ? a.Muted : null;

    public void SetVolume(string app, float volume) => Apps[app] = (volume, Apps[app].Muted);

    public void SetMuted(string app, bool muted) => Apps[app] = (Apps[app].Volume, muted);

    public void SetMasterVolume(float volume) => MasterVolume = volume;

    public void SetMasterMuted(bool muted) => MasterMuted = muted;

    public void SetMicrophoneMuted(bool muted) => MicrophoneMuted = muted;

    public string? NextOutputDevice() => "Headset";

    public string? SetOutputDevice(string deviceId) => deviceId == "dev1" ? "Speakers" : null;

    public string? ActivateProfile(Guid profileId)
    {
        ActivatedProfile = profileId;
        return "Gaming";
    }

    public bool IsGame(string app) => Games.Contains(app);

    public bool IsBrowser(string app) => GameDetector.IsBrowser(app);

    public string DisplayName(string app) => app.Replace(".exe", string.Empty, StringComparison.Ordinal);
}

public sealed class MacroExecutorTests
{
    private static MacroFeedback? Run(FakeMixer mixer, params MacroAction[] actions) =>
        MacroExecutor.Execute(new MacroDefinition { Actions = [.. actions] }, mixer, "Master", "Mic", "All");

    [Test]
    public void Volume_steps_snap_and_clamp()
    {
        var m = new FakeMixer();
        m.Apps["discord.exe"] = (0.72f, false);
        var fb = Run(m, new MacroAction { Type = MacroActionType.VolumeDown, Target = "discord.exe", Value = 5 });
        Assert.Near(0.67, m.Apps["discord.exe"].Volume);
        Assert.Equal("discord", fb!.Title);
        Run(m, new MacroAction { Type = MacroActionType.SetVolume, Target = "discord.exe", Value = 150 });
        Assert.Near(1.0, m.Apps["discord.exe"].Volume);
    }

    [Test]
    public void Toggle_mute_and_missing_app_is_ignored()
    {
        var m = new FakeMixer();
        m.Apps["spotify.exe"] = (1f, false);
        Run(m, new MacroAction { Type = MacroActionType.ToggleMute, Target = "spotify.exe" });
        Assert.True(m.Apps["spotify.exe"].Muted);
        Assert.Null(Run(m, new MacroAction { Type = MacroActionType.ToggleMute, Target = "notrunning.exe" }));
    }

    [Test]
    public void Game_and_browser_targets_resolve_groups()
    {
        var m = new FakeMixer();
        m.Apps["cs2.exe"] = (0.5f, false);
        m.Apps["chrome.exe"] = (0.5f, false);
        m.Apps["msedge.exe"] = (0.5f, false);
        m.Games.Add("cs2.exe");
        Run(m, new MacroAction { Type = MacroActionType.SetVolume, Target = MacroTargets.Game, Value = 100 },
               new MacroAction { Type = MacroActionType.Mute, Target = MacroTargets.Browser });
        Assert.Near(1.0, m.Apps["cs2.exe"].Volume);
        Assert.True(m.Apps["chrome.exe"].Muted && m.Apps["msedge.exe"].Muted);
        Assert.False(m.Apps["cs2.exe"].Muted);
    }

    [Test]
    public void Mute_all_except_game()
    {
        var m = new FakeMixer();
        m.Apps["cs2.exe"] = (1f, true);
        m.Apps["discord.exe"] = (1f, false);
        m.Games.Add("cs2.exe");
        var fb = Run(m, new MacroAction { Type = MacroActionType.MuteAllExceptGame });
        Assert.False(m.Apps["cs2.exe"].Muted);
        Assert.True(m.Apps["discord.exe"].Muted);
        Assert.Equal(FeedbackKind.MuteAll, fb!.Kind);
    }

    [Test]
    public void Master_mic_device_and_profile_actions()
    {
        var m = new FakeMixer();
        Run(m, new MacroAction { Type = MacroActionType.MasterVolumeUp, Value = 10 });
        Assert.Near(0.6, m.MasterVolume!.Value);
        Assert.Equal(FeedbackKind.Microphone, Run(m, new MacroAction { Type = MacroActionType.ToggleMicMute })!.Kind);
        Assert.True(m.MicrophoneMuted!.Value);
        Assert.Equal("Speakers", Run(m, new MacroAction { Type = MacroActionType.SetOutputDevice, Target = "dev1" })!.Title);
        var id = Guid.NewGuid();
        Run(m, new MacroAction { Type = MacroActionType.ActivateProfile, Target = id.ToString() });
        Assert.Equal(id, m.ActivatedProfile);
    }

    [Test]
    public void Multiple_actions_last_feedback_wins()
    {
        var m = new FakeMixer();
        m.Apps["discord.exe"] = (0.5f, false);
        var fb = Run(m, new MacroAction { Type = MacroActionType.VolumeUp, Target = "discord.exe", Value = 5 },
                        new MacroAction { Type = MacroActionType.ToggleMasterMute });
        Assert.Equal("Master", fb!.Title);
        Assert.Near(0.55, m.Apps["discord.exe"].Volume);
    }

    [Test]
    public void Conflicts_only_between_enabled_macros_with_same_keys()
    {
        var key = new HotkeyBinding { Modifiers = HotkeyModifiers.Control, VirtualKey = 0x41 };
        var a = new MacroDefinition { Hotkey = key.Clone() };
        var b = new MacroDefinition { Hotkey = key.Clone() };
        var c = new MacroDefinition { Hotkey = key.Clone(), Enabled = false };
        var d = new MacroDefinition { Hotkey = new HotkeyBinding { Modifiers = HotkeyModifiers.Alt, VirtualKey = 0x41 } };
        var conflicts = HotkeyConflicts.Find([a, b, c, d]);
        Assert.Equal(2, conflicts.Count);
        Assert.Equal(b.Id, conflicts[a.Id].Single());
    }

    [Test]
    public void Duplicate_is_disabled_and_independent()
    {
        var a = new MacroDefinition { Name = "A", Actions = [new MacroAction { Type = MacroActionType.Mute, Target = "x.exe" }] };
        var copy = a.Duplicate("A (copy)");
        Assert.False(copy.Enabled);
        Assert.True(copy.Id != a.Id);
        copy.Actions[0].Target = "y.exe";
        Assert.Equal("x.exe", a.Actions[0].Target);
    }
}

public sealed class ProfileTests
{
    [Test]
    public void Built_in_profiles_match_the_spec()
    {
        var gaming = BuiltInProfiles.Create().Single(p => p.Name == "Gaming");
        Assert.Equal(100, ProfileResolver.Resolve(gaming, "cs2.exe", isGame: true, isBrowser: false, isSystemSounds: false).Volume);
        Assert.Equal(70, ProfileResolver.Resolve(gaming, "discord.exe", false, false, false).Volume);
        Assert.Equal(10, ProfileResolver.Resolve(gaming, "chrome.exe", false, true, false).Volume);
        Assert.True(ProfileResolver.Resolve(gaming, "obs64.exe", false, false, false).IsEmpty);
    }

    [Test]
    public void Others_volume_skips_system_sounds_and_exact_rule_wins()
    {
        var music = BuiltInProfiles.Create().Single(p => p.Name == "Music");
        Assert.Equal(100, ProfileResolver.Resolve(music, "spotify.exe", false, false, false).Volume);
        Assert.Equal(20, ProfileResolver.Resolve(music, "discord.exe", false, false, false).Volume);
        Assert.True(ProfileResolver.Resolve(music, "@system-sounds", false, false, true).IsEmpty);
    }

    [Test]
    public void Focus_mutes_and_rules_unmute_when_switching()
    {
        var all = BuiltInProfiles.Create();
        Assert.True(ProfileResolver.Resolve(all.Single(p => p.Name == "Focus"), "discord.exe", false, false, false).Mute == true);
        Assert.True(ProfileResolver.Resolve(all.Single(p => p.Name == "Gaming"), "discord.exe", false, false, false).Mute == false);
    }

    [Test]
    public void Auto_profile_activates_and_restores_previous()
    {
        var game = new AudioProfile { Name = "CS", AutoActivateApps = ["cs2.exe"] };
        var manual = Guid.NewGuid();
        var c = new AutoProfileController();
        Assert.Equal(AutoProfileAction.None, c.Evaluate(new HashSet<string> { "discord.exe" }, [game], manual).Action);

        var start = c.Evaluate(new HashSet<string> { "cs2.exe" }, [game], manual);
        Assert.Equal(AutoProfileAction.Activate, start.Action);
        Assert.Equal(game.Id, start.ProfileId);
        Assert.Equal(AutoProfileAction.None, c.Evaluate(new HashSet<string> { "cs2.exe" }, [game], game.Id).Action);

        var stop = c.Evaluate(new HashSet<string>(), [game], game.Id);
        Assert.Equal(AutoProfileAction.Restore, stop.Action);
        Assert.Equal(manual, stop.RestoreProfileId);
    }

    [Test]
    public void Switching_between_auto_profiles_keeps_original_previous()
    {
        var a = new AudioProfile { AutoActivateApps = ["a.exe"] };
        var b = new AudioProfile { AutoActivateApps = ["b.exe"] };
        var c = new AutoProfileController();
        c.Evaluate(new HashSet<string> { "a.exe" }, [a, b], null);
        Assert.Equal(b.Id, c.Evaluate(new HashSet<string> { "b.exe" }, [a, b], a.Id).ProfileId);
        var stop = c.Evaluate(new HashSet<string>(), [a, b], b.Id);
        Assert.Equal(AutoProfileAction.Restore, stop.Action);
        Assert.Null(stop.RestoreProfileId);
    }

    [Test]
    public void Seeding_happens_once_with_disabled_examples()
    {
        var s = new AppSettings();
        DefaultContent.EnsureSeeded(s);
        Assert.Equal(4, s.Profiles.Count);
        Assert.Equal(5, s.Macros.Count);
        Assert.True(s.Macros.All(m => !m.Enabled));
        Assert.Equal(s.Profiles.Single(p => p.Name == "Streaming").Id.ToString(), s.Macros.Single(m => m.Name == "Streaming").Actions[0].Target);

        s.Profiles.Clear();
        DefaultContent.EnsureSeeded(s);
        Assert.Equal(0, s.Profiles.Count); // deleted by the user: not re-added
    }

    [Test]
    public void Profile_export_import_round_trip_with_new_ids()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ad-profiles-{Guid.NewGuid():N}.json");
        try
        {
            var original = BuiltInProfiles.Create();
            original[0].Hotkey = new HotkeyBinding { VirtualKey = 0x70 };
            ProfileTransfer.Export(path, original);
            var imported = ProfileTransfer.Import(path);
            Assert.Equal(4, imported.Count);
            Assert.True(imported[0].Id != original[0].Id);
            Assert.True(imported[0].Hotkey.IsEmpty);
            Assert.Equal(4, imported[0].Rules.Count);

            File.WriteAllText(path, "nope");
            var threw = false;
            try
            {
                ProfileTransfer.Import(path);
            }
            catch (InvalidDataException)
            {
                threw = true;
            }

            Assert.True(threw);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void Settings_with_macros_and_profiles_round_trip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ad-settings-{Guid.NewGuid():N}.json");
        try
        {
            var s = new AppSettings();
            DefaultContent.EnsureSeeded(s);
            s.ActiveProfileId = s.Profiles[1].Id;
            s.Overlay.Position = OverlayPosition.BottomCenter;
            SettingsStore.ExportTo(path, s);
            var back = SettingsStore.ImportFrom(path);
            Assert.Equal(5, back.Macros.Count);
            Assert.Equal(MacroActionType.VolumeDown, back.Macros[0].Actions[0].Type);
            Assert.Equal(s.Profiles[1].Id, back.ActiveProfileId);
            Assert.Equal(OverlayPosition.BottomCenter, back.Overlay.Position);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void Active_profile_pointing_to_deleted_profile_is_cleared()
    {
        var s = new AppSettings { ActiveProfileId = Guid.NewGuid() }.Normalize();
        Assert.Null(s.ActiveProfileId);
    }
}

public sealed class GameAndDeviceTests
{
    private static readonly List<string> None = [];

    [Test]
    public void Detects_games_by_store_folders_and_known_names()
    {
        Assert.True(GameDetector.IsLikelyGame("eldenring.exe", @"D:\SteamLibrary\steamapps\common\ELDEN RING\Game\eldenring.exe", None, None));
        Assert.True(GameDetector.IsLikelyGame("someindie.exe", @"C:\Program Files\Epic Games\Indie\someindie.exe", None, None));
        Assert.True(GameDetector.IsLikelyGame("valorant-win64-shipping.exe", null, None, None));
        Assert.False(GameDetector.IsLikelyGame("steamwebhelper.exe", @"C:\Steam\steamapps\common\x\steamwebhelper.exe", None, None));
        Assert.False(GameDetector.IsLikelyGame("discord.exe", @"C:\Users\a\AppData\Local\Discord\discord.exe", None, None));
    }

    [Test]
    public void User_overrides_win()
    {
        Assert.True(GameDetector.IsLikelyGame("emulator.exe", @"C:\Emu\emulator.exe", ["emulator.exe"], None));
        Assert.False(GameDetector.IsLikelyGame("cs2.exe", null, None, ["cs2.exe"]));
        Assert.True(GameDetector.IsBrowser("opera_gx.exe"));
        Assert.False(GameDetector.IsBrowser("discord.exe"));
    }

    [Test]
    public void Next_output_device_wraps_and_needs_two()
    {
        var a = new AudioDeviceInfo("a", "Speakers", DeviceFlow.Output, false, false);
        var b = new AudioDeviceInfo("b", "Headset", DeviceFlow.Output, true, false);
        var mic = new AudioDeviceInfo("m", "Mic", DeviceFlow.Input, true, true);
        Assert.Equal("a", DeviceCycle.Next([a, b, mic])!.Id);
        Assert.Equal("b", DeviceCycle.Next([a with { IsDefault = true }, b with { IsDefault = false }])!.Id);
        Assert.Null(DeviceCycle.Next([a, mic]));
    }
}
