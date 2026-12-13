using System;
using System.Collections.Generic;

// Pure allocation operations. They do not write the player inventory or save.
// An owned vehicle beyond the two physical capacities remains in Overflow.
internal static class NeonVillaGarageAllocation
{
    internal sealed class Layout
    {
        internal readonly List<string> First = new List<string>();
        internal readonly List<string> Second = new List<string>();
        internal readonly List<string> Overflow = new List<string>();
    }

    internal static Layout Migrate(IReadOnlyList<string> owned, IReadOnlyList<string> first,
        IReadOnlyList<string> second, int firstCapacity, int secondCapacity)
    {
        if (owned == null || firstCapacity < 0 || secondCapacity < 0) throw new ArgumentException("Invalid garage allocation");
        var result = new Layout();
        var available = new HashSet<string>(owned, StringComparer.Ordinal);
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        // Preserve existing visible bays first, preferring the first villa when
        // a legacy save displays the same physical car in both properties.
        AddVisible(first, firstCapacity, result.First, available, assigned);
        AddVisible(second, secondCapacity, result.Second, available, assigned);
        Fill(first, result, firstCapacity, secondCapacity, available, assigned);
        Fill(second, result, firstCapacity, secondCapacity, available, assigned);
        Fill(owned, result, firstCapacity, secondCapacity, available, assigned);
        return result;
    }

    private static void AddVisible(IReadOnlyList<string> source, int capacity, List<string> destination,
        HashSet<string> available, HashSet<string> assigned)
    {
        if (source == null) return;
        for (int i = 0; i < source.Count && i < capacity; i++)
        {
            string id = source[i];
            if (!string.IsNullOrEmpty(id) && available.Contains(id) && assigned.Add(id)) destination.Add(id);
        }
    }

    private static void Fill(IReadOnlyList<string> source, Layout layout, int firstCapacity, int secondCapacity,
        HashSet<string> available, HashSet<string> assigned)
    {
        if (source == null) return;
        foreach (string id in source)
        {
            if (string.IsNullOrEmpty(id) || !available.Contains(id) || !assigned.Add(id)) continue;
            if (layout.First.Count < firstCapacity) layout.First.Add(id);
            else if (layout.Second.Count < secondCapacity) layout.Second.Add(id);
            else layout.Overflow.Add(id);
        }
    }

    internal static bool TryMove(Layout layout, bool fromFirst, string id, int destinationCapacity)
    {
        if (layout == null || string.IsNullOrEmpty(id) || destinationCapacity < 0) return false;
        var source = fromFirst ? layout.First : layout.Second;
        var destination = fromFirst ? layout.Second : layout.First;
        if (!source.Contains(id) || destination.Contains(id) || destination.Count >= destinationCapacity) return false;
        source.Remove(id);
        destination.Add(id);
        return true;
    }
}
