using System.Collections.Concurrent;
using System.Runtime.Versioning;
using AudioDeck.Audio.Windows;
using AudioDeck.Core;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Mixer;

// AudioDeck.Probe: exercises the real WindowsAudioEngine + ChannelRegistry exactly as the app does,
// but in a console, so the audio layer can be validated (and bugs reported) independently of the UI.
//
//   AudioDeck.Probe                  watch for 30 s: sessions, external changes, peak levels
//   AudioDeck.Probe set <exe> <0-100>
//   AudioDeck.Probe mute <exe>
//   AudioDeck.Probe master <0-100>

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("AudioDeck.Probe needs Windows 10 or 11.");
    return 2;
}

return Probe.Run(args);

[SupportedOSPlatform("windows")]
internal static class Probe
{
    public static int Run(string[] args)
    {
        Log.Initialize(AppPaths.LogDirectory);
        var context = new PumpContext();
        SynchronizationContext.SetSynchronizationContext(context);

        using var engine = new WindowsAudioEngine(context);
        using var registry = new ChannelRegistry(engine);
        var ready = false;

        engine.StatusChanged += (_, s) => Console.WriteLine($"[status] {s}");
        registry.MasterChanged += (_, m) => Console.WriteLine(m is null
            ? "[master] none"
            : $"[master] {m.DeviceName}  {VolumeMath.ToPercent(m.Volume)}%{(m.IsMuted ? "  MUTED" : string.Empty)}");
        registry.ChannelsReset += (_, _) =>
        {
            ready = true;
            Console.WriteLine($"[reset] {registry.Channels.Count} channel(s)");
            foreach (var c in registry.Channels)
            {
                Print("  ", c);
            }
        };
        registry.ChannelAdded += (_, c) => Print("[added] ", c);
        registry.ChannelRemoved += (_, c) => Console.WriteLine($"[removed] {c.DisplayName} ({c.Key})");
        registry.ChannelChanged += (_, c) => Print("[changed] ", c);

        engine.Start();
        context.PumpUntil(() => ready, TimeSpan.FromSeconds(10));

        switch (args.FirstOrDefault()?.ToLowerInvariant())
        {
            case "set" when args.Length == 3 && int.TryParse(args[2], out var pct):
                registry.SetVolume(new AppKey(args[1]), VolumeMath.FromPercent(pct));
                context.PumpFor(TimeSpan.FromMilliseconds(500));
                Console.WriteLine($"Set {args[1]} to {pct}%. Check the Windows volume mixer.");
                return 0;

            case "mute" when args.Length == 2:
                var ch = registry.Find(new AppKey(args[1]));
                if (ch is null)
                {
                    Console.Error.WriteLine($"No channel '{args[1]}'.");
                    return 1;
                }

                registry.SetMute(ch.Key, !ch.IsMuted);
                context.PumpFor(TimeSpan.FromMilliseconds(500));
                Console.WriteLine($"{ch.DisplayName} muted = {ch.IsMuted}");
                return 0;

            case "master" when args.Length == 2 && int.TryParse(args[1], out var mpct):
                registry.SetMasterVolume(VolumeMath.FromPercent(mpct));
                context.PumpFor(TimeSpan.FromMilliseconds(500));
                return 0;
        }

        Console.WriteLine("Watching for 30 s. Play continuous audio (music/video), change volumes in Windows, start/stop apps...");
        Console.WriteLine("[levels] = loudest peak in each 2 s window, 0-100 on a -60..0 dBFS scale.");
        var until = DateTime.UtcNow.AddSeconds(30);
        var nextLevels = DateTime.UtcNow.AddSeconds(2);
        var masterMax = 0f;
        var channelMax = new Dictionary<AppKey, float>();
        while (DateTime.UtcNow < until)
        {
            // Sample at ~20 Hz like the UI would, keep the max per window.
            context.PumpFor(TimeSpan.FromMilliseconds(50));
            masterMax = Math.Max(masterMax, engine.GetMasterPeak());
            foreach (var c in registry.Channels)
            {
                channelMax[c.Key] = Math.Max(channelMax.GetValueOrDefault(c.Key), registry.GetPeak(c));
            }

            if (DateTime.UtcNow >= nextLevels)
            {
                nextLevels = DateTime.UtcNow.AddSeconds(2);
                var levels = registry.Channels
                    .Select(c => $"{c.DisplayName}:{VolumeMath.AmplitudeToMeter(channelMax.GetValueOrDefault(c.Key)) * 100:0}")
                    .Prepend($"MASTER:{VolumeMath.AmplitudeToMeter(masterMax) * 100:0}");
                Console.WriteLine("[levels] " + string.Join("  ", levels));
                masterMax = 0f;
                channelMax.Clear();
            }
        }

        return 0;
    }

    private static void Print(string prefix, AppChannel c) =>
        Console.WriteLine($"{prefix}{c.DisplayName,-24} {c.Key,-22} {VolumeMath.ToPercent(c.Volume),3}%" +
                          $"{(c.IsMuted ? " MUTED" : string.Empty)}{(c.IsActive ? " ▶" : string.Empty)}  sessions={c.SessionCount}");
}

/// <summary>Single-threaded SynchronizationContext pumped by the main thread (stands in for the WPF dispatcher).</summary>
internal sealed class PumpContext : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

    public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    public void PumpFor(TimeSpan duration)
    {
        var end = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < end)
        {
            var remaining = end - DateTime.UtcNow;
            if (_queue.TryTake(out var item, remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining))
            {
                item.Callback(item.State);
            }
        }
    }

    public void PumpUntil(Func<bool> condition, TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (!condition() && DateTime.UtcNow < end)
        {
            PumpFor(TimeSpan.FromMilliseconds(50));
        }
    }
}
