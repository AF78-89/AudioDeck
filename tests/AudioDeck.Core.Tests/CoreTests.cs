using AudioDeck.Core.Audio;
using AudioDeck.Core.Mixer;
using AudioDeck.Core.Settings;

namespace AudioDeck.Core.Tests;

public sealed class AppIdentityTests
{
    [Test]
    public void Key_is_case_insensitive_file_name()
    {
        Assert.Equal(new AppKey("discord.exe"), AppIdentity.FromExecutablePath(@"C:\Users\A\AppData\Local\Discord\app-1.0.9170\Discord.exe"));
    }

    [Test]
    public void Key_survives_app_update_to_new_folder()
    {
        var before = AppIdentity.FromExecutablePath(@"C:\Discord\app-1.0.9169\Discord.exe");
        var after = AppIdentity.FromExecutablePath(@"C:\Discord\app-1.0.9170\Discord.exe");
        Assert.Equal(before, after);
    }

    [Test]
    public void Helper_processes_are_grouped_under_main_app()
    {
        Assert.Equal(new AppKey("steam.exe"), AppIdentity.FromExecutablePath(@"C:\Steam\bin\cef\steamwebhelper.exe"));
    }

    [Test]
    public void Empty_path_is_unknown()
    {
        Assert.Equal(AppKey.Unknown, AppIdentity.FromExecutablePath(null));
        Assert.Equal(AppKey.Unknown, AppIdentity.FromExecutablePath("  "));
    }

    [Test]
    public void Extracts_path_from_session_identifier()
    {
        const string id = @"{0.0.0.00000000}.{6a1b0c3e-1111-2222-3333-444455556666}|\Device\HarddiskVolume3\Program Files\Mozilla Firefox\firefox.exe%b{00000000-0000-0000-0000-000000000000}";
        Assert.Equal(@"\Device\HarddiskVolume3\Program Files\Mozilla Firefox\firefox.exe", AppIdentity.ExtractExecutablePath(id));
        Assert.Equal(new AppKey("firefox.exe"), AppIdentity.FromExecutablePath(AppIdentity.ExtractExecutablePath(id)));
    }

    [Test]
    public void System_sounds_identifier_has_no_path()
    {
        Assert.Null(AppIdentity.ExtractExecutablePath("{0.0.0.00000000}.{abc}|#%b{A9EF3FD9-4240-455E-A4D5-F2B3301887B2}"));
        Assert.Null(AppIdentity.ExtractExecutablePath("garbage"));
        Assert.Null(AppIdentity.ExtractExecutablePath(null));
    }

    [Test]
    public void Display_name_prefers_curated_then_session_then_version_info()
    {
        Assert.Equal("Steam", AppIdentity.ResolveDisplayName(new AppKey("steam.exe"), null, "Steam Client Bootstrapper", "Steam"));
        Assert.Equal("My Game", AppIdentity.ResolveDisplayName(new AppKey("game.exe"), "My Game", "Unreal", null));
        Assert.Equal("Cool Tool", AppIdentity.ResolveDisplayName(new AppKey("tool.exe"), "@%SystemRoot%\\x.dll,-1", "Cool Tool", null));
        Assert.Equal("Product", AppIdentity.ResolveDisplayName(new AppKey("x.exe"), "", "Application", "Product"));
        Assert.Equal("My game", AppIdentity.ResolveDisplayName(new AppKey("my_game.exe"), null, null, null));
    }
}

public sealed class VolumeMathTests
{
    [Test]
    public void Percent_round_trip()
    {
        Assert.Equal(0, VolumeMath.ToPercent(0));
        Assert.Equal(50, VolumeMath.ToPercent(0.5f));
        Assert.Equal(100, VolumeMath.ToPercent(1.2f));
        Assert.Equal(0, VolumeMath.ToPercent(float.NaN));
        Assert.Near(0.37, VolumeMath.FromPercent(37));
    }

    [Test]
    public void Step_snaps_and_clamps()
    {
        Assert.Near(0.55, VolumeMath.Step(0.503f, 5));
        Assert.Near(1.0, VolumeMath.Step(0.98f, 5));
        Assert.Near(0.0, VolumeMath.Step(0.02f, -5));
    }

    [Test]
    public void Meter_is_logarithmic()
    {
        Assert.Near(1.0, VolumeMath.AmplitudeToMeter(1f));
        Assert.Near(0.0, VolumeMath.AmplitudeToMeter(0f));
        Assert.Near(0.0, VolumeMath.AmplitudeToMeter(0.0001f)); // -80 dB, below floor
        Assert.Near(0.0, VolumeMath.AmplitudeToMeter(0.001f)); // exactly -60 dB = floor
        Assert.Near(0.5, VolumeMath.AmplitudeToMeter(0.0316228f), 1e-4); // -30 dB is the middle
        Assert.Near(1.0 - (6.0206 / 60), VolumeMath.AmplitudeToMeter(0.5f), 1e-3);
    }
}

public sealed class MeterSmootherTests
{
    [Test]
    public void Attack_is_instant_release_is_gradual()
    {
        var m = new MeterSmoother { ReleasePerSecond = 1.0 };
        m.Update(0.8, 0.033);
        Assert.Near(0.8, m.Level);
        m.Update(0.0, 0.1);
        Assert.Near(0.7, m.Level);
        m.Update(0.0, 0.25);
        Assert.Near(0.45, m.Level);
    }

    [Test]
    public void Peak_holds_then_falls()
    {
        var m = new MeterSmoother { ReleasePerSecond = 10, PeakHold = TimeSpan.FromSeconds(1), PeakReleasePerSecond = 1 };
        m.Update(0.9, 0.01);
        for (var i = 0; i < 9; i++)
        {
            m.Update(0, 0.1);
        }

        Assert.Near(0.9, m.Peak);
        m.Update(0, 0.2);
        m.Update(0, 0.2);
        Assert.Near(0.5, m.Peak, 1e-6); // held 1.0 s, then fell 0.4 over 0.4 s
    }

    [Test]
    public void Reports_no_change_when_silent()
    {
        var m = new MeterSmoother();
        Assert.False(m.Update(0, 0.033));
    }
}

public sealed class ChannelRegistryTests : IDisposable
{
    private readonly FakeAudioEngine _engine = new();
    private readonly ChannelRegistry _registry;

    public ChannelRegistryTests() => _registry = new ChannelRegistry(_engine);

    [Test]
    public void Multiple_sessions_of_one_app_become_one_channel()
    {
        _engine.RaiseReset(
            FakeAudioEngine.Session("a", "chrome.exe", 0.4f, pid: 1),
            FakeAudioEngine.Session("b", "chrome.exe", 0.8f, pid: 2),
            FakeAudioEngine.Session("c", "discord.exe"));

        Assert.Equal(2, _registry.Channels.Count);
        var chrome = Assert.NotNull(_registry.Find(new AppKey("chrome.exe")));
        Assert.Equal(2, chrome.SessionCount);
        Assert.Near(0.8, chrome.Volume);
    }

    [Test]
    public void Set_volume_fans_out_to_every_session()
    {
        _engine.RaiseReset(
            FakeAudioEngine.Session("a", "chrome.exe", 0.4f),
            FakeAudioEngine.Session("b", "chrome.exe", 0.8f));

        _registry.SetVolume(new AppKey("chrome.exe"), 0.25f);

        Assert.Equal(2, _engine.VolumeCalls.Count);
        Assert.True(_engine.VolumeCalls.All(c => Math.Abs(c.Volume - 0.25f) < 1e-6));
        Assert.Near(0.25, _registry.Find(new AppKey("chrome.exe"))!.Volume);
    }

    [Test]
    public void Set_volume_clamps_input()
    {
        _engine.RaiseReset(FakeAudioEngine.Session("a", "x.exe"));
        _registry.SetVolume(new AppKey("x.exe"), 3f);
        Assert.Near(1.0, _engine.VolumeCalls.Single().Volume);
    }

    [Test]
    public void Channel_is_muted_only_when_all_sessions_are()
    {
        _engine.RaiseReset(
            FakeAudioEngine.Session("a", "game.exe", muted: true),
            FakeAudioEngine.Session("b", "game.exe", muted: false));
        Assert.False(_registry.Find(new AppKey("game.exe"))!.IsMuted);

        _registry.SetMute(new AppKey("game.exe"), true);
        Assert.True(_registry.Find(new AppKey("game.exe"))!.IsMuted);
        Assert.Equal(2, _engine.MuteCalls.Count);
    }

    [Test]
    public void Added_and_removed_sessions_raise_channel_events()
    {
        var added = new List<AppKey>();
        var removed = new List<AppKey>();
        var changed = 0;
        _registry.ChannelAdded += (_, c) => added.Add(c.Key);
        _registry.ChannelRemoved += (_, c) => removed.Add(c.Key);
        _registry.ChannelChanged += (_, _) => changed++;

        _engine.RaiseAdded(FakeAudioEngine.Session("a", "spotify.exe"));
        _engine.RaiseAdded(FakeAudioEngine.Session("b", "spotify.exe"));
        _engine.RaiseRemoved("a");
        Assert.Equal(1, added.Count);
        Assert.Equal(0, removed.Count);
        Assert.Equal(2, changed);

        _engine.RaiseRemoved("b");
        Assert.Equal(new AppKey("spotify.exe"), removed.Single());
        Assert.Equal(0, _registry.Channels.Count);
    }

    [Test]
    public void Expired_session_change_removes_it()
    {
        _engine.RaiseAdded(FakeAudioEngine.Session("a", "obs64.exe"));
        _engine.RaiseChanged(FakeAudioEngine.Session("a", "obs64.exe", activity: SessionActivity.Expired));
        Assert.Equal(0, _registry.Channels.Count);
    }

    [Test]
    public void External_change_updates_channel()
    {
        _engine.RaiseAdded(FakeAudioEngine.Session("a", "discord.exe", 1f));
        _engine.RaiseChanged(FakeAudioEngine.Session("a", "discord.exe", 0.3f, activity: SessionActivity.Inactive));
        var ch = _registry.Find(new AppKey("discord.exe"))!;
        Assert.Near(0.3, ch.Volume);
        Assert.False(ch.IsActive);
    }

    [Test]
    public void Peak_is_max_across_sessions()
    {
        _engine.RaiseReset(FakeAudioEngine.Session("a", "chrome.exe"), FakeAudioEngine.Session("b", "chrome.exe"));
        _engine.Peaks["a"] = 0.2f;
        _engine.Peaks["b"] = 0.6f;
        Assert.Near(0.6, _registry.GetPeak(_registry.Find(new AppKey("chrome.exe"))!));
    }

    [Test]
    public void Removing_unknown_session_is_ignored()
    {
        _engine.RaiseRemoved("nope");
        Assert.Equal(0, _registry.Channels.Count);
    }

    [Test]
    public void Master_volume_is_forwarded_and_tracked()
    {
        _engine.RaiseMaster(new MasterInfo("dev", "Speakers", 0.5f, false));
        _registry.SetMasterVolume(0.9f);
        Assert.Near(0.9, _engine.MasterVolumeSet!.Value);
        Assert.Near(0.9, _registry.Master!.Volume);
    }

    public void Dispose()
    {
        _registry.Dispose();
        _engine.Dispose();
    }
}

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "audiodeck-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_dir, "settings.json");

    [Test]
    public void Missing_file_gives_defaults()
    {
        var s = new SettingsStore(FilePath).Load();
        Assert.Equal(AppSettings.DefaultAccent, s.AccentColor);
        Assert.Equal(30, s.MeterRefreshHz);
        Assert.True(s.CheckForUpdates);
    }

    [Test]
    public void Round_trip_preserves_values()
    {
        var store = new SettingsStore(FilePath);
        var original = new AppSettings
        {
            Language = "pt-PT",
            AccentColor = "#8b5cf6",
            UiScale = 1.25,
        };
        original.Window.Placement = new NativePlacement { Left = 10, Top = 20, Right = 1210, Bottom = 720, Maximized = true };
        original.Window.AlwaysOnTop = true;
        original.Mixer.Mode = ChannelLayoutMode.Compact;
        original.Mixer.Pinned.Add(new PinnedApp { Key = "discord.exe", DisplayName = "Discord", ExecutablePath = @"C:\d\Discord.exe" });
        original.Mixer.Order.AddRange(["discord.exe", "spotify.exe"]);
        original.MiniMixer.IsOpen = true;
        original.CheckForUpdates = false;
        Assert.True(store.Save(original));

        var s = store.Load();
        Assert.Equal("pt-PT", s.Language);
        Assert.Equal("#8B5CF6", s.AccentColor);
        Assert.Near(1.25, s.UiScale);
        Assert.Equal(1200, s.Window.Placement!.Right - s.Window.Placement.Left);
        Assert.True(s.Window.Placement.Maximized);
        Assert.True(s.Window.AlwaysOnTop);
        Assert.Equal(ChannelLayoutMode.Compact, s.Mixer.Mode);
        Assert.Equal("Discord", s.Mixer.Pinned.Single().DisplayName);
        Assert.Equal(2, s.Mixer.Order.Count);
        Assert.True(s.MiniMixer.IsOpen);
        Assert.False(s.CheckForUpdates);
        Assert.False(File.Exists(FilePath + ".tmp"));
        Assert.True(File.ReadAllText(FilePath).Contains("\"compact\"", StringComparison.OrdinalIgnoreCase), "enum stored as text");
    }

    [Test]
    public void Layout_lists_are_cleaned()
    {
        var layout = new MixerLayoutSettings
        {
            Order = ["Discord.exe", "discord.exe", " ", "steam.exe"],
            Hidden = ["steam.exe", "chrome.exe"],
            Pinned = [new PinnedApp { Key = "Steam.exe" }, new PinnedApp { Key = "steam.exe" }, new PinnedApp { Key = "" }],
        }.Normalize();

        Assert.Equal(2, layout.Order.Count);
        Assert.Equal("steam.exe", layout.Pinned.Single().Key);
        Assert.Equal("chrome.exe", layout.Hidden.Single()); // pinned wins over hidden
    }

    [Test]
    public void Invalid_placement_is_dropped()
    {
        var s = new AppSettings();
        s.Window.Placement = new NativePlacement { Left = 0, Top = 0, Right = 10, Bottom = 10 };
        s.Normalize();
        Assert.Null(s.Window.Placement);
    }

    [Test]
    public void Corrupt_file_falls_back_and_is_backed_up()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");
        var s = new SettingsStore(FilePath).Load();
        Assert.Equal("auto", s.Language);
        Assert.True(Directory.EnumerateFiles(_dir, "settings.json.corrupt-*").Any());
    }

    [Test]
    public void Out_of_range_values_are_normalized()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{ "meterRefreshHz": 500, "uiScale": 9, "accentColor": "red", "language": "xx", "mixer": null, "window": null }""");
        var s = new SettingsStore(FilePath).Load();
        Assert.Equal(60, s.MeterRefreshHz);
        Assert.Near(2.0, s.UiScale);
        Assert.NotNull(s.Mixer);
        Assert.NotNull(s.Window);
        Assert.Equal(AppSettings.DefaultAccent, s.AccentColor);
        Assert.Equal("auto", s.Language);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}

public sealed class PlacementValidatorTests
{
    private static readonly ScreenRect Primary = new(0, 0, 1920, 1040);
    private static readonly ScreenRect Right = new(1920, 0, 1080, 1880); // vertical second monitor

    [Test]
    public void First_run_is_centered_on_primary()
    {
        var p = PlacementValidator.Validate(null, [Primary], 1280, 760, 640, 420);
        Assert.Near(320, p.Left);
        Assert.Near(140, p.Top);
    }

    [Test]
    public void Valid_position_on_second_monitor_is_kept()
    {
        var saved = new WindowPlacement { Left = 1950, Top = 100, Width = 1000, Height = 1600 };
        var p = PlacementValidator.Validate(saved, [Primary, Right], 1280, 760, 640, 420);
        Assert.Near(1950, p.Left);
        Assert.Near(1600, p.Height);
    }

    [Test]
    public void Position_on_unplugged_monitor_is_recentered()
    {
        var saved = new WindowPlacement { Left = 2200, Top = 100, Width = 900, Height = 1500 };
        var p = PlacementValidator.Validate(saved, [Primary], 1280, 760, 640, 420);
        Assert.True(p.Left >= 0 && p.Right() <= 1920, $"left={p.Left}");
    }

    [Test]
    public void Oversized_window_shrinks_to_monitor()
    {
        var saved = new WindowPlacement { Left = 0, Top = 0, Width = 3000, Height = 2000 };
        var p = PlacementValidator.Validate(saved, [Primary], 1280, 760, 640, 420);
        Assert.Near(1920, p.Width);
        Assert.Near(1040, p.Height);
    }

    [Test]
    public void Garbage_values_fall_back_to_default()
    {
        var saved = new WindowPlacement { Left = double.NaN, Top = 0, Width = 10, Height = 10 };
        var p = PlacementValidator.Validate(saved, [Primary], 1280, 760, 640, 420);
        Assert.Near(1280, p.Width);
    }
}

internal static class PlacementExtensions
{
    public static double Right(this WindowPlacement p) => p.Left + p.Width;
}

public sealed class ChannelOrderingTests
{
    private const string Sys = "@system-sounds";

    private static MixerLayoutSettings Layout(string[]? order = null, string[]? pinned = null, string[]? hidden = null) => new()
    {
        Order = [.. order ?? []],
        Pinned = [.. (pinned ?? []).Select(k => new PinnedApp { Key = k, DisplayName = k })],
        Hidden = [.. hidden ?? []],
    };

    [Test]
    public void Discovery_order_with_system_sounds_last()
    {
        var result = ChannelOrdering.Arrange(["a.exe", Sys, "b.exe"], Layout(), Sys);
        Assert.Equal("a.exe,b.exe,@system-sounds", string.Join(",", result));
    }

    [Test]
    public void Saved_order_wins_and_new_apps_go_last()
    {
        var result = ChannelOrdering.Arrange(["a.exe", "b.exe", "c.exe", "new.exe"], Layout(order: ["c.exe", "a.exe", "b.exe"]), Sys);
        Assert.Equal("c.exe,a.exe,b.exe,new.exe", string.Join(",", result));
    }

    [Test]
    public void Pinned_first_even_when_offline_and_hidden_excluded()
    {
        var layout = Layout(order: ["spotify.exe", "discord.exe"], pinned: ["discord.exe", "spotify.exe"], hidden: ["steam.exe"]);
        var result = ChannelOrdering.Arrange(["chrome.exe", "steam.exe", "discord.exe"], layout, Sys);
        Assert.Equal("spotify.exe,discord.exe,chrome.exe", string.Join(",", result));
    }

    [Test]
    public void Move_reorders_and_persists()
    {
        var layout = Layout();
        string[] shown = ["a.exe", "b.exe", "c.exe"];
        Assert.True(ChannelOrdering.Move(layout, shown, "c.exe", "a.exe"));
        Assert.Equal("c.exe,a.exe,b.exe", string.Join(",", layout.Order));
        Assert.Equal("c.exe,a.exe,b.exe", string.Join(",", ChannelOrdering.Arrange(shown, layout, Sys)));
    }

    [Test]
    public void Move_across_pin_boundary_is_refused()
    {
        var layout = Layout(pinned: ["a.exe"]);
        Assert.False(ChannelOrdering.Move(layout, ["a.exe", "b.exe"], "b.exe", "a.exe"));
        Assert.Equal(0, layout.Order.Count);
    }

    [Test]
    public void Step_moves_one_position_within_bounds()
    {
        var layout = Layout();
        string[] shown = ["a.exe", "b.exe", "c.exe"];
        Assert.True(ChannelOrdering.Step(layout, shown, "a.exe", +1));
        Assert.Equal("b.exe,a.exe,c.exe", string.Join(",", layout.Order));
        Assert.False(ChannelOrdering.Step(layout, ["b.exe", "a.exe", "c.exe"], "c.exe", +1));
    }

    [Test]
    public void Commit_keeps_positions_of_closed_apps()
    {
        var layout = Layout(order: ["a.exe", "game.exe", "b.exe", "c.exe"]);
        ChannelOrdering.Commit(layout, ["b.exe", "a.exe", "c.exe"]);
        Assert.Equal("b.exe,a.exe,game.exe,c.exe", string.Join(",", layout.Order));

        // game.exe comes back: it reappears between a and c.
        var result = ChannelOrdering.Arrange(["a.exe", "b.exe", "c.exe", "game.exe"], layout, Sys);
        Assert.Equal("b.exe,a.exe,game.exe,c.exe", string.Join(",", result));
    }
}
