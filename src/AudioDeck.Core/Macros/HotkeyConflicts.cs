namespace AudioDeck.Core.Macros;

/// <summary>Finds enabled macros that share the same key combination.</summary>
public static class HotkeyConflicts
{
    /// <returns>For each conflicting macro id, the ids of the other macros using the same keys.</returns>
    public static IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> Find(IEnumerable<(Guid Id, bool Enabled, HotkeyBinding Hotkey)> bindings)
    {
        var active = bindings.Where(b => b.Enabled && !b.Hotkey.IsEmpty).ToList();
        var result = new Dictionary<Guid, IReadOnlyList<Guid>>();
        foreach (var group in active.GroupBy(b => (b.Hotkey.Modifiers, b.Hotkey.VirtualKey)).Where(g => g.Count() > 1))
        {
            var ids = group.Select(g => g.Id).ToList();
            foreach (var id in ids)
            {
                result[id] = ids.Where(other => other != id).ToList();
            }
        }

        return result;
    }

    public static IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> Find(IEnumerable<MacroDefinition> macros) =>
        Find(macros.Select(m => (m.Id, m.Enabled, m.Hotkey)));
}
