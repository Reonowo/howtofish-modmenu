using System.Collections.Generic;
using HowToFish.ModMenu.Spawn;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class SpawnSearchTests
{
    private static readonly List<SpawnEntry> Catalog = new List<SpawnEntry>
    {
        new SpawnEntry(55, "Badball", "badball", isCreature: false, isBoss: false, hasDrip: false, quietWhenDead: false),
        new SpawnEntry(20, "Cod", "cod", isCreature: true, isBoss: false, hasDrip: true, quietWhenDead: false),
        new SpawnEntry(6, "Blue Shark", "blueshark", isCreature: true, isBoss: true, hasDrip: false, quietWhenDead: false),
        new SpawnEntry(74, "Albatross Head", "albatrosshead", isCreature: false, isBoss: false, hasDrip: false, quietWhenDead: false),
    };

    private static List<SpawnEntry> Run(SpawnFilter filter, string query)
    {
        var results = new List<SpawnEntry>();
        SpawnSearch.Filter(Catalog, filter, query, results);
        return results;
    }

    [Fact]
    public void TheThreeFiltersPartitionTheCatalogWithNoOverlapAndNoLoss()
    {
        var all = Run(SpawnFilter.All, string.Empty);
        var items = Run(SpawnFilter.Items, string.Empty);
        var fish = Run(SpawnFilter.Fish, string.Empty);

        Assert.Equal(Catalog.Count, all.Count);
        Assert.Equal(all.Count, items.Count + fish.Count);
        foreach (var entry in items)
            Assert.False(entry.IsCreature, $"{entry.DisplayName} is in Items but is a creature");
        foreach (var entry in fish)
            Assert.True(entry.IsCreature, $"{entry.DisplayName} is in Fish but is not a creature");
    }

    [Fact]
    public void MatchingIgnoresCaseAndSpaces()
    {
        // the picker shows "Blue Shark"; the dev-console key is "blueshark". both spellings, and
        // anything in between, have to find the same row
        foreach (var query in new[] { "blue shark", "BLUESHARK", "Blue Shark", " blueSHARK " })
        {
            var results = Run(SpawnFilter.All, query);
            Assert.Single(results);
            Assert.Equal("Blue Shark", results[0].DisplayName);
        }
    }

    [Fact]
    public void MatchingIsASubstringSoAPartialQueryStillFinds()
    {
        var results = Run(SpawnFilter.All, "albatross");
        Assert.Single(results);
        Assert.Equal("Albatross Head", results[0].DisplayName);
    }

    [Fact]
    public void AnEmptyQueryReturnsTheFilteredSetUnchanged()
    {
        foreach (var query in new[] { null, string.Empty, "   " })
        {
            Assert.Equal(2, Run(SpawnFilter.Fish, query).Count);
            Assert.Equal(2, Run(SpawnFilter.Items, query).Count);
        }
    }

    [Fact]
    public void NoMatchReturnsAnEmptyListNotTheFullOne()
    {
        Assert.Empty(Run(SpawnFilter.All, "sturgeon"));
        // and the filter still applies on top of a query that would otherwise match
        Assert.Empty(Run(SpawnFilter.Items, "cod"));
    }

    [Fact]
    public void FilterClearsTheCallersListSoItCanBeReusedEveryFrame()
    {
        var results = new List<SpawnEntry> { Catalog[0], Catalog[1] };
        SpawnSearch.Filter(Catalog, SpawnFilter.All, "sturgeon", results);
        Assert.Empty(results);
    }

    [Fact]
    public void NormalizeHandlesNullAndEmpty()
    {
        Assert.Equal(string.Empty, SpawnSearch.Normalize(null));
        Assert.Equal(string.Empty, SpawnSearch.Normalize("   "));
        Assert.Equal("bowheadwhale", SpawnSearch.Normalize("Bowhead Whale"));
    }
}
