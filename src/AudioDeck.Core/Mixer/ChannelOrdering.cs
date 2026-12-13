using AudioDeck.Core.Settings;

namespace AudioDeck.Core.Mixer;

/// <summary>
/// Decides which channels the mixer shows and in what order. Pure and fully tested.
///
/// Rules:
/// 1. Pinned channels come first, even when their app is closed (shown "offline").
/// 2. Then live, non-hidden channels.
/// 3. Within each group, the user's saved order wins; channels never ordered keep discovery
///    order, with "System sounds" last.
/// </summary>
public static class ChannelOrdering
{
    /// <param name="liveKeys">Keys of channels with audio sessions now, in discovery order.</param>
    /// <param name="layout">Saved layout.</param>
    /// <param name="systemSoundsKey">Key of the system-sounds channel.</param>
    public static IReadOnlyList<string> Arrange(IEnumerable<string> liveKeys, MixerLayoutSettings layout, string systemSoundsKey)
    {
        var live = liveKeys.Distinct(StringComparer.Ordinal).ToList();

        var pinned = layout.Pinned.Select(p => p.Key);
        var unpinned = live.Where(k => !layout.IsPinned(k) && !layout.IsHidden(k));

        return [.. Sort(pinned, layout.Order, systemSoundsKey), .. Sort(unpinned, layout.Order, systemSoundsKey)];
    }

    /// <summary>
    /// Moves <paramref name="key"/> onto the position of <paramref name="targetKey"/> inside the
    /// currently displayed list, and records the result in <see cref="MixerLayoutSettings.Order"/>.
    /// Moves across the pinned/unpinned boundary are refused (pin or unpin instead).
    /// </summary>
    /// <returns>True when the order changed.</returns>
    public static bool Move(MixerLayoutSettings layout, IReadOnlyList<string> displayed, string key, string targetKey)
    {
        var from = IndexOf(displayed, key);
        var to = IndexOf(displayed, targetKey);
        if (from < 0 || to < 0 || from == to || layout.IsPinned(key) != layout.IsPinned(targetKey))
        {
            return false;
        }

        var list = displayed.ToList();
        list.RemoveAt(from);
        list.Insert(to, key);
        Commit(layout, list);
        return true;
    }

    /// <summary>Moves one step left (-1) or right (+1) within its group. Keyboard-accessible alternative to drag and drop.</summary>
    public static bool Step(MixerLayoutSettings layout, IReadOnlyList<string> displayed, string key, int direction)
    {
        var from = IndexOf(displayed, key);
        var to = from + Math.Sign(direction);
        return from >= 0 && to >= 0 && to < displayed.Count && Move(layout, displayed, key, displayed[to]);
    }

    /// <summary>Saves the displayed order while keeping remembered positions of channels not on screen.</summary>
    public static void Commit(MixerLayoutSettings layout, IReadOnlyList<string> displayed)
    {
        var shown = new HashSet<string>(displayed, StringComparer.Ordinal);
        var result = new List<string>(displayed.Count + layout.Order.Count);
        var cursor = 0;

        // Merge: keep each off-screen key just before the first on-screen key that followed it before.
        foreach (var old in layout.Order)
        {
            if (shown.Contains(old))
            {
                // Flush displayed keys up to and including this one.
                var index = IndexOf(displayed, old);
                while (cursor <= index && cursor < displayed.Count)
                {
                    result.Add(displayed[cursor++]);
                }
            }
            else
            {
                result.Add(old);
            }
        }

        while (cursor < displayed.Count)
        {
            result.Add(displayed[cursor++]);
        }

        layout.Order = result.Distinct(StringComparer.Ordinal).ToList();
    }

    private static IEnumerable<string> Sort(IEnumerable<string> keys, List<string> order, string systemSoundsKey)
    {
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < order.Count; i++)
        {
            rank.TryAdd(order[i], i);
        }

        return keys
            .Select((k, discovery) => (Key: k, Discovery: discovery))
            .OrderBy(x => rank.ContainsKey(x.Key) ? 0 : 1)
            .ThenBy(x => rank.TryGetValue(x.Key, out var r) ? r : 0)
            .ThenBy(x => x.Key == systemSoundsKey ? 1 : 0)
            .ThenBy(x => x.Discovery)
            .Select(x => x.Key);
    }

    private static int IndexOf(IReadOnlyList<string> list, string key)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == key)
            {
                return i;
            }
        }

        return -1;
    }
}
