using System.Collections.Generic;
using HowToFish.ModMenu.Aim;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class TargetScoringTests
{
    private const float DeepWater = -1000f;

    private static ScoringContext Context(TargetPriority priority, float waterFloor = DeepWater)
        => new ScoringContext(Vector3.zero, Vector3.forward, 45f, 100f, waterFloor, priority);

    // a creature dead on the crosshair at 60 m, and a player well off-axis but close at 11 m
    private static readonly AimCandidate Centred =
        new AimCandidate(TargetPool.Creature, new Vector3(0f, 0f, 60f), Vector3.zero, 1f);
    private static readonly AimCandidate CloseButOffAxis =
        new AimCandidate(TargetPool.Player, new Vector3(5f, 0f, 10f), Vector3.zero, 0.2f);

    [Fact]
    public void CrosshairPriorityPrefersAlignment()
    {
        var candidates = new List<AimCandidate> { CloseButOffAxis, Centred };
        Assert.Equal(1, TargetScoring.SelectBest(candidates, Context(TargetPriority.Crosshair)));
    }

    [Fact]
    public void DistancePriorityPrefersProximity()
    {
        var candidates = new List<AimCandidate> { CloseButOffAxis, Centred };
        Assert.Equal(0, TargetScoring.SelectBest(candidates, Context(TargetPriority.Distance)));
    }

    [Fact]
    public void LowestHealthPriorityLeadsOnHealthWithAngleAsTiebreak()
    {
        var candidates = new List<AimCandidate> { CloseButOffAxis, Centred };
        Assert.Equal(0, TargetScoring.SelectBest(candidates, Context(TargetPriority.LowestHealth)));

        // equal health: the angle tiebreak decides, so the centred candidate wins
        var tied = new List<AimCandidate>
        {
            new AimCandidate(TargetPool.Player, new Vector3(5f, 0f, 10f), Vector3.zero, 0.5f),
            new AimCandidate(TargetPool.Creature, new Vector3(0f, 0f, 60f), Vector3.zero, 0.5f),
        };
        Assert.Equal(1, TargetScoring.SelectBest(tied, Context(TargetPriority.LowestHealth)));
    }

    [Fact]
    public void PoolsAreScoredInOneOrderingRatherThanSeparately()
    {
        // scoring the pools separately would let the nearby fish out-compete the player who is
        // shooting at you; here the player is simply better aligned and must win outright
        var candidates = new List<AimCandidate>
        {
            new AimCandidate(TargetPool.Creature, new Vector3(3f, 0f, 8f), Vector3.zero, 1f),
            new AimCandidate(TargetPool.Player, new Vector3(0.5f, 0f, 40f), Vector3.zero, 1f),
            new AimCandidate(TargetPool.Creature, new Vector3(-6f, 0f, 12f), Vector3.zero, 1f),
        };
        var best = TargetScoring.SelectBest(candidates, Context(TargetPriority.Crosshair));
        Assert.Equal(1, best);
        Assert.Equal(TargetPool.Player, candidates[best].Pool);
    }

    [Fact]
    public void ASubmergedCandidateIsRejectedHoweverWellItScores()
    {
        // requirevisible does not catch this: the shipped linecast mask is level | boat, and water
        // is in neither, so line of sight to a fish two metres down passes cleanly
        const float waterFloor = -0.25f;
        var fish = new AimCandidate(TargetPool.Creature, new Vector3(0f, -2f, 8f), Vector3.zero, 0.1f);
        var context = Context(TargetPriority.LowestHealth, waterFloor);

        Assert.Equal(RejectReason.Submerged, TargetScoring.Reject(fish, context));
        Assert.Equal(-1, TargetScoring.SelectBest(new List<AimCandidate> { fish }, context));
    }

    [Fact]
    public void ADescendingTargetPassesThePreFilterAndFailsThePostSolveTest()
    {
        // the common case, since creatures head for the water rather than away from it
        const float waterFloor = -0.25f;
        var muzzle = new Vector3(0f, 10f, 0f);
        var aimPoint = new Vector3(0f, 2f, 30f);
        var velocity = new Vector3(0f, -6f, 0f);
        var context = new ScoringContext(muzzle, Vector3.forward, 45f, 100f, waterFloor, TargetPriority.Crosshair);
        var candidate = new AimCandidate(TargetPool.Creature, aimPoint, velocity, 1f);

        Assert.Equal(RejectReason.None, TargetScoring.Reject(candidate, context));

        var solution = Ballistics.Solve(muzzle, aimPoint, velocity, 60f, 0f, 1f / 50f, 6f);
        Assert.True(solution.HasSolution);
        Assert.False(Ballistics.IsReachable(solution, muzzle, 1000f, 1f, waterFloor));
    }

    [Fact]
    public void RejectReportsRangeAndConeSeparately()
    {
        var context = Context(TargetPriority.Crosshair);
        var far = new AimCandidate(TargetPool.Player, new Vector3(0f, 0f, 150f), Vector3.zero, 1f);
        var behind = new AimCandidate(TargetPool.Player, new Vector3(0f, 0f, -20f), Vector3.zero, 1f);
        Assert.Equal(RejectReason.OutOfRange, TargetScoring.Reject(far, context));
        Assert.Equal(RejectReason.OutOfCone, TargetScoring.Reject(behind, context));
        Assert.Equal(RejectReason.None, TargetScoring.Reject(Centred, context));
    }

    [Fact]
    public void SelectBestReturnsMinusOneWhenEverythingIsFiltered()
        => Assert.Equal(-1, TargetScoring.SelectBest(new List<AimCandidate>(), Context(TargetPriority.Crosshair)));

    [Fact]
    public void ABossUsesTheMaintainedMaximumRatherThanMaxHp()
    {
        // 1000 base hp in a four-player lobby: getbossmaxhp = 1000 + 1000*3*0.5 = 2500. a boss on
        // half health has hp = 1250, so hp/maxhp = 1.25 and clamps to 1.0 - the naive denominator
        // reads a half-dead boss as untouched, and lowesthealth would never pick it
        const int maxHp = 1000;
        const int maintained = 2500;
        Assert.Equal(2500, TargetScoring.EffectiveMaxHp(maxHp, true, maintained, maintained));
        Assert.Equal(0.5f, TargetScoring.HealthFraction(1250, TargetScoring.EffectiveMaxHp(maxHp, true, maintained, maintained)), 4);
        Assert.Equal(1f, TargetScoring.HealthFraction(1250, maxHp), 4);
    }

    [Fact]
    public void TheBossMaximumNeverShrinksWhenAPlayerLeaves()
    {
        // updatebossmaxhp returns early when the synced value already exceeds the recomputed one,
        // so the maintained maximum ratchets. a live recomputation follows the player count back
        // down, and a badly damaged boss would then read as full health
        const int maxHp = 1000;
        const int maintained = 2500;   // set while four players were in the lobby
        const int fallbackAfterDeparture = 2000;   // getbossmaxhp with three players
        Assert.Equal(2500, TargetScoring.EffectiveMaxHp(maxHp, true, maintained, fallbackAfterDeparture));
        Assert.True(TargetScoring.HealthFraction(1900, 2500) < TargetScoring.HealthFraction(1900, fallbackAfterDeparture));
    }

    [Fact]
    public void NonBossesAndUnpopulatedMaximaFallBack()
    {
        Assert.Equal(1000, TargetScoring.EffectiveMaxHp(1000, false, 9999, 9999));
        Assert.Equal(2500, TargetScoring.EffectiveMaxHp(1000, true, 0, 2500));
        Assert.Equal(1f, TargetScoring.HealthFraction(50, 0), 5);
        Assert.Equal(0f, TargetScoring.HealthFraction(-10, 100), 5);
    }
}
