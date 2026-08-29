using HowToFish.ModMenu.Spawn;
using Xunit;

namespace HowToFish.ModMenu.Tests;

// the matrix is exactly the kind of table that rots silently: it is short, it reads as obvious, and
// every cell is a different combination of host role, creature-ness and boss-ness
public class SpawnRulesTests
{
    // real ids and names from assemblies/spawnables.md, so a failure message is readable.
    // beer really is a creature (id 56) and badball really is a plain item (id 55) - the spec had
    // used beer for both at one point, which is why the fixture spells it out
    private static readonly SpawnEntry PlainItem =
        new SpawnEntry(55, "Badball", "badball", isCreature: false, isBoss: false, hasDrip: false, quietWhenDead: false);
    private static readonly SpawnEntry PlainFish =
        new SpawnEntry(20, "Cod", "cod", isCreature: true, isBoss: false, hasDrip: true, quietWhenDead: false);
    private static readonly SpawnEntry DriplessFish =
        new SpawnEntry(56, "Beer", "beer", isCreature: true, isBoss: false, hasDrip: false, quietWhenDead: false);
    private static readonly SpawnEntry LoudBoss =
        new SpawnEntry(5, "Albatross", "albatross", isCreature: true, isBoss: true, hasDrip: false, quietWhenDead: false);
    // v1 ships NO audited-quiet boss, so this fixture is synthetic on purpose: a matrix that only
    // ever sees quietWhenDead == false would pass while silently hardcoding the rejection
    private static readonly SpawnEntry QuietBoss =
        new SpawnEntry(12, "Pufferfish", "pufferfish", isCreature: true, isBoss: true, hasDrip: false, quietWhenDead: true);

    private static readonly SpawnEntry[] AllEntries = { PlainItem, PlainFish, DriplessFish, LoudBoss, QuietBoss };
    private static readonly SpawnVariant[] AllVariants =
        { SpawnVariant.Alive, SpawnVariant.Dead, SpawnVariant.Drip, SpawnVariant.DripDead };

    [Fact]
    public void AliveIsAllowedForEveryEntryOnBothSides()
    {
        // spec §4: spawn reaches all 84 from either side. buyitem carries no capability the host
        // path lacks, so this row of the matrix has no exceptions at all
        foreach (var host in new[] { true, false })
            foreach (var entry in AllEntries)
                Assert.True(SpawnRules.Allows(entry, SpawnVariant.Alive, host, out _),
                    $"{entry.DisplayName} alive host={host}");
    }

    [Fact]
    public void OnlyCreaturesCanBeKilledOrDripped()
    {
        foreach (var host in new[] { true, false })
            foreach (var variant in new[] { SpawnVariant.Dead, SpawnVariant.Drip, SpawnVariant.DripDead })
                Assert.False(SpawnRules.Allows(PlainItem, variant, host, out _),
                    $"badball {variant} host={host}");
    }

    [Fact]
    public void DripIsHostOnlyAndReachesBossesToo()
    {
        foreach (var entry in new[] { PlainFish, DriplessFish, LoudBoss, QuietBoss })
            foreach (var variant in new[] { SpawnVariant.Drip, SpawnVariant.DripDead })
                Assert.False(SpawnRules.Allows(entry, variant, isHost: false, out _),
                    $"{entry.DisplayName} {variant} on a client");

        // alive drip on a boss simply starts a normal (confirm-gated) boss fight, so the
        // quietWhenDead question does not apply to it
        Assert.True(SpawnRules.Allows(PlainFish, SpawnVariant.Drip, isHost: true, out _));
        Assert.True(SpawnRules.Allows(LoudBoss, SpawnVariant.Drip, isHost: true, out _));
    }

    [Fact]
    public void AClientCannotSpawnADeadBossButCanKillAnOrdinaryCreature()
    {
        Assert.False(SpawnRules.Allows(LoudBoss, SpawnVariant.Dead, isHost: false, out _));
        Assert.False(SpawnRules.Allows(QuietBoss, SpawnVariant.Dead, isHost: false, out _));
        Assert.True(SpawnRules.Allows(PlainFish, SpawnVariant.Dead, isHost: false, out _));
        Assert.True(SpawnRules.Allows(DriplessFish, SpawnVariant.Dead, isHost: false, out _));
        // pins the clause ORDER, not just the refusal: drip is checked before the boss clause, so a
        // client asking for drip dead on a boss hears about drip, the nearer obstacle, not the boss
        Assert.False(SpawnRules.Allows(LoudBoss, SpawnVariant.DripDead, isHost: false, out var reason));
        Assert.Contains("drip", reason);
    }

    [Fact]
    public void AHostCanSpawnADeadBossOnlyWhenItIsAuditedQuiet()
    {
        // the one cell that contradicts the otherwise-uniform "the host can do anything to a
        // creature" intuition: an unaudited boss is refused on the host as well (spec §7.1)
        foreach (var variant in new[] { SpawnVariant.Dead, SpawnVariant.DripDead })
        {
            Assert.False(SpawnRules.Allows(LoudBoss, variant, isHost: true, out _), $"albatross {variant} on host");
            Assert.True(SpawnRules.Allows(QuietBoss, variant, isHost: true, out _), $"quiet boss {variant} on host");
        }
        // and an ordinary creature is unaffected by the boss audit in either direction
        Assert.True(SpawnRules.Allows(PlainFish, SpawnVariant.Dead, isHost: true, out _));
        Assert.True(SpawnRules.Allows(PlainFish, SpawnVariant.DripDead, isHost: true, out _));
    }

    [Fact]
    public void EveryCellCarriesAReasonWhenBlockedAndNoneWhenAllowed()
    {
        foreach (var host in new[] { true, false })
            foreach (var entry in AllEntries)
                foreach (var variant in AllVariants)
                {
                    var allowed = SpawnRules.Allows(entry, variant, host, out var reason);
                    if (allowed)
                        Assert.Null(reason);
                    else
                        Assert.False(string.IsNullOrWhiteSpace(reason),
                            $"{entry.DisplayName} {variant} host={host} was blocked with no reason");
                }
    }

    [Fact]
    public void DripWithoutAMeshIsAllowedAndCarriesTheNote()
    {
        // 21 of the 60 creatures have no drip mesh. setdrip still sets a real synced flag that the
        // journal and item.hover read, so this is a note, not a rejection - the single case most
        // likely to be "tidied" into a block later
        Assert.True(SpawnRules.Allows(DriplessFish, SpawnVariant.Drip, isHost: true, out _));
        Assert.False(string.IsNullOrWhiteSpace(SpawnRules.Note(DriplessFish, SpawnVariant.Drip)));
        Assert.False(string.IsNullOrWhiteSpace(SpawnRules.Note(DriplessFish, SpawnVariant.DripDead)));
        Assert.Null(SpawnRules.Note(PlainFish, SpawnVariant.Drip));
        Assert.Null(SpawnRules.Note(DriplessFish, SpawnVariant.Alive));
        Assert.Null(SpawnRules.Note(DriplessFish, SpawnVariant.Dead));
    }

    [Fact]
    public void AlbatrossIsRecordedAsNotQuietWhenDead()
    {
        // the only species actually audited, and it fails: its onstartclient scream coroutine and
        // most of its fixedupdate ignore isdead (spec §7.1)
        Assert.False(SpawnRules.IsQuietWhenDead("albatross"));
    }

    [Fact]
    public void DistanceIsClampedBecauseTheSliderBoundsNeverReachTheConfigFile()
    {
        // setting<t>.bind passes no acceptablevaluerange, so min/max are presentation metadata and
        // a hand-edited cfg can hold anything. unclamped, this value multiplies a camera-forward
        // vector into object.instantiate, so a non-finite one would network a non-finite position
        Assert.Equal(SpawnRules.MinDistance, SpawnRules.ClampDistance(SpawnRules.MinDistance - 1f));
        Assert.Equal(SpawnRules.MinDistance, SpawnRules.ClampDistance(-50f));
        Assert.Equal(SpawnRules.MaxDistance, SpawnRules.ClampDistance(SpawnRules.MaxDistance + 1f));
        Assert.Equal(SpawnRules.MaxDistance, SpawnRules.ClampDistance(9999f));
        // in range passes through untouched, so the clamp never quietly moves a legitimate setting
        Assert.Equal(2f, SpawnRules.ClampDistance(2f));
        Assert.Equal(SpawnRules.MinDistance, SpawnRules.ClampDistance(SpawnRules.MinDistance));
        Assert.Equal(SpawnRules.MaxDistance, SpawnRules.ClampDistance(SpawnRules.MaxDistance));
    }

    [Fact]
    public void ClampDistanceRejectsNonFiniteValues()
    {
        // nan is the case a plain min/max clamp silently passes through, because every comparison
        // against it is false - it has to be tested for explicitly, so it is asserted explicitly
        Assert.Equal(SpawnRules.MinDistance, SpawnRules.ClampDistance(float.NaN));
        Assert.Equal(SpawnRules.MinDistance, SpawnRules.ClampDistance(float.NegativeInfinity));
        Assert.Equal(SpawnRules.MaxDistance, SpawnRules.ClampDistance(float.PositiveInfinity));
        foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Assert.False(float.IsNaN(SpawnRules.ClampDistance(value))
                || float.IsInfinity(SpawnRules.ClampDistance(value)),
                $"clampdistance({value}) stayed non-finite");
    }

    [Fact]
    public void EveryVariantHasADistinctLabel()
    {
        var labels = new System.Collections.Generic.HashSet<string>();
        foreach (var variant in AllVariants)
        {
            var label = SpawnRules.Label(variant);
            Assert.False(string.IsNullOrWhiteSpace(label));
            Assert.True(labels.Add(label), $"duplicate label '{label}'");
        }
    }
}
