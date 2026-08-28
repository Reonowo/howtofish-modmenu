using System.Collections.Generic;
using UnityEngine;

namespace HowToFish.ModMenu.Aim;

public enum TargetPool
{
    Player,
    Creature,
}

public enum TargetPriority
{
    Crosshair,
    Distance,
    LowestHealth,
}

// why a candidate was not taken. the overlay reports the reason for the best rejected candidate,
// so a silent "no lock" reads as a number instead of a mystery. the values past submerged are set
// by the feature, which owns the game-side tests
public enum RejectReason
{
    None,
    PoolDisabled,
    NotAlive,
    OutOfRange,
    OutOfCone,
    Submerged,
    NoLineOfSight,
    NoSolution,
    Unreachable,
}

public readonly struct AimCandidate
{
    public readonly TargetPool Pool;
    public readonly Vector3 AimPoint;
    public readonly Vector3 Velocity;    // world velocity, boat-corrected for players
    public readonly float HealthFraction;

    public AimCandidate(TargetPool pool, Vector3 aimPoint, Vector3 velocity, float healthFraction)
    {
        Pool = pool;
        AimPoint = aimPoint;
        Velocity = velocity;
        HealthFraction = healthFraction;
    }
}

public readonly struct ScoringContext
{
    public readonly Vector3 Origin;      // camera position, matching the shipped assist
    public readonly Vector3 Forward;
    public readonly float AcquireConeDegrees;
    public readonly float MaxDistance;
    public readonly float WaterFloor;    // WaterHeight - 0.5 + WaterMargin
    public readonly TargetPriority Priority;

    public ScoringContext(Vector3 origin, Vector3 forward, float acquireConeDegrees,
        float maxDistance, float waterFloor, TargetPriority priority)
    {
        Origin = origin;
        Forward = forward;
        AcquireConeDegrees = acquireConeDegrees;
        MaxDistance = maxDistance;
        WaterFloor = waterFloor;
        Priority = priority;
    }
}

// players and creatures are scored in one pass and carry no intrinsic bias: the two menu toggles
// decide participation. scoring the pools separately would let a nearby fish out-compete a player
// who is shooting at you
public static class TargetScoring
{
    public static RejectReason Reject(in AimCandidate candidate, in ScoringContext context)
    {
        var offset = candidate.AimPoint - context.Origin;
        var distanceSquared = offset.sqrMagnitude;
        if (distanceSquared <= Mathf.Epsilon || distanceSquared > context.MaxDistance * context.MaxDistance)
            return RejectReason.OutOfRange;

        var alignment = Vector3.Dot(context.Forward.normalized, offset) / Mathf.Sqrt(distanceSquared);
        if (alignment < Mathf.Cos(context.AcquireConeDegrees * Mathf.Deg2Rad))
            return RejectReason.OutOfCone;

        // a projectile is retired the first tick its position falls below the plane, so no
        // sustained trajectory delivers damage under it. the aim point, not the origin, is what is
        // tested: a creature straddling the plane is rejected, which is the conservative choice
        if (candidate.AimPoint.y < context.WaterFloor)
            return RejectReason.Submerged;

        return RejectReason.None;
    }

    // starts from the shipped function so the feature sits in the same numeric world as the system
    // the game already contains; the priority modes only reweight it
    public static float Cost(in AimCandidate candidate, in ScoringContext context)
    {
        var offset = candidate.AimPoint - context.Origin;
        var distanceSquared = Mathf.Max(offset.sqrMagnitude, Mathf.Epsilon);
        var maxSquared = Mathf.Max(context.MaxDistance * context.MaxDistance, Mathf.Epsilon);
        var alignment = Vector3.Dot(context.Forward.normalized, offset) / Mathf.Sqrt(distanceSquared);
        var alignmentRange = Mathf.Max(1f - Mathf.Cos(context.AcquireConeDegrees * Mathf.Deg2Rad), Mathf.Epsilon);

        var angleTerm = (1f - alignment) / alignmentRange;
        var distanceTerm = distanceSquared / maxSquared;

        switch (context.Priority)
        {
            case TargetPriority.Distance:
                return distanceTerm + angleTerm * 0.1f;
            case TargetPriority.LowestHealth:
                return candidate.HealthFraction + angleTerm * 0.1f;
            default:
                return angleTerm + distanceTerm * 0.1f;
        }
    }

    public static int SelectBest(IReadOnlyList<AimCandidate> candidates, in ScoringContext context)
    {
        var best = -1;
        var bestCost = float.MaxValue;
        for (var i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            if (Reject(candidate, context) != RejectReason.None)
                continue;
            var cost = Cost(candidate, context);
            if (cost >= bestCost)
                continue;
            bestCost = cost;
            best = i;
        }
        return best;
    }

    /// <summary>
    /// MaxHp is the wrong denominator for a boss: Creature.Awake initialises a boss to
    /// BossManager.GetBossMaxHp(MaxHp, mult), so a full-health boss in a four-player lobby reports
    /// Hp/MaxHp of 2.5. Prefer the game's own maintained maximum, which ratchets and never shrinks;
    /// recomputing GetBossMaxHp per frame follows the player count back down, so after a departure
    /// a badly damaged boss reads as full health - exactly backwards for LowestHealth.
    /// </summary>
    public static int EffectiveMaxHp(int maxHp, bool isBoss, int maintainedBossMaxHp, int fallbackBossMaxHp)
    {
        if (!isBoss)
            return maxHp;
        return maintainedBossMaxHp > 0 ? maintainedBossMaxHp : fallbackBossMaxHp;
    }

    // the clamp is a guard, not the mechanism: getting the denominator right is what does the work
    public static float HealthFraction(int hp, int effectiveMaxHp)
        => effectiveMaxHp <= 0 ? 1f : Mathf.Clamp01(hp / (float)effectiveMaxHp);
}
