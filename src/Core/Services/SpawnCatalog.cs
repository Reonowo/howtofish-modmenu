using System;
using System.Collections.Generic;
using HowToFish.ModMenu.Spawn;

namespace HowToFish.ModMenu.Core.Services;

// the picker's rows, built from the game's own prefab registry. built lazily and cached, because
// gameinfo.awake is what fills _allitems and the plugin loads before it; an empty dictionary is
// retried on the next access rather than cached as an empty catalog
public static class SpawnCatalog
{
    private static readonly List<SpawnEntry> _entries = new List<SpawnEntry>();

    public static IReadOnlyList<SpawnEntry> Entries
    {
        get
        {
            if (_entries.Count == 0)
                Build();
            return _entries;
        }
    }

    private static void Build()
    {
        // _allitems rather than _nametospawnable: this one yields (id, item) pairs directly, and
        // the byte id is exactly what buyitem needs. creature : item and creature prefabs live
        // under resources/items/creatures, so this one registry holds items and fish alike
        var registry = GameInfo._allItems;
        if (registry == null || registry.Count == 0)
            return;
        // built into a local list and only committed below: an exception partway through the loop
        // must not leave _entries half-built, because the retry contract keys off _entries.Count
        // == 0 and a partial catalog would never be seen as empty again
        var built = new List<SpawnEntry>();
        foreach (var pair in registry)
        {
            var prefab = pair.Value;
            if (prefab == null)
                continue;
            // deadplayer is registered like any other item but is not generically spawnable: its
            // onstartserver dereferences a syncvar<player> that defaults to null, so a plain
            // instantiate + spawn nres on the HOST, from either path. the only legitimate producer
            // initialises it first (playerdying.cs:135-136), which needs a target player and
            // carries resurrection state - a differently shaped feature. blocklisted, never listed,
            // so it needs no disabled-button reason either
            if (prefab is DeadPlayer)
                continue;
            // classification is by c# type, NOT by prefab.Creature: the item component caches
            // (_creature, _weapon, _fish, _tool, _deadPlayer) are assigned in awake, which never
            // runs on a prefab asset, so every one of them reads null here. exactly the trap
            // item._type sets. _id, _bossType and _dripMesh below are all [SerializeField] and are
            // therefore the only three that are meaningful before instantiate
            var creature = prefab as Creature;
            var name = prefab.name;
            var key = SpawnSearch.Normalize(name);
            built.Add(new SpawnEntry(
                prefab.ID,
                name,
                key,
                creature != null,
                creature != null && creature.BossType != BossType.None,
                creature != null && creature.DripMesh != null,
                creature != null && SpawnRules.IsQuietWhenDead(key)));
        }
        // dictionary enumeration order is unspecified; sort so the picker is stable across sessions
        built.Sort(CompareByName);
        _entries.AddRange(built);
    }

    private static int CompareByName(SpawnEntry a, SpawnEntry b)
        => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
}
