using System.Collections.Generic;

namespace HowToFish.ModMenu.Spawn;

public enum SpawnFilter
{
    All,
    Items,
    Fish,
}

public static class SpawnSearch
{
    // the same key shape gameinfo builds (name.replace(" ","").tolower()), except invariant, so a
    // result never depends on the machine's culture
    public static string Normalize(string text)
        => string.IsNullOrEmpty(text) ? string.Empty : text.Replace(" ", string.Empty).ToLowerInvariant();

    // "fish" is creature-ness and nothing else. item._type is not serialized, so creature, crab,
    // bird, melee and fishingrod all report itemtype.item - filtering on type would misclassify
    // most of the list
    public static bool InFilter(in SpawnEntry entry, SpawnFilter filter)
    {
        switch (filter)
        {
            case SpawnFilter.Items:
                return !entry.IsCreature;
            case SpawnFilter.Fish:
                return entry.IsCreature;
            default:
                return true;
        }
    }

    // normalizedquery must already have been through normalize; filter below does that once per
    // rebuild rather than once per row
    public static bool Matches(in SpawnEntry entry, SpawnFilter filter, string normalizedQuery)
        => InFilter(entry, filter)
           && (string.IsNullOrEmpty(normalizedQuery) || entry.Key.Contains(normalizedQuery));

    // writes into a caller-owned list so the picker can rebuild on every imgui event without
    // allocating. the list is cleared first, so a null or empty catalog yields an empty result
    // rather than a stale one
    public static void Filter(IReadOnlyList<SpawnEntry> catalog, SpawnFilter filter, string query,
        List<SpawnEntry> results)
    {
        results.Clear();
        if (catalog == null)
            return;
        var normalized = Normalize(query);
        for (var i = 0; i < catalog.Count; i++)
            if (Matches(catalog[i], filter, normalized))
                results.Add(catalog[i]);
    }
}
