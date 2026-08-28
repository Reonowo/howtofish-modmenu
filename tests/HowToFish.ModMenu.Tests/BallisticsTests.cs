using System;
using HowToFish.ModMenu.Aim;
using UnityEngine;
using Xunit;
// the referenced UnityEngine.dll + UnityEngine.CoreModule.dll both bring UnityEngine.Random into
// scope alongside System.Random, which the brief's bare "Random" cannot resolve (CS0104) - not
// present in the brief's own listing, added here purely to disambiguate to the intended System.Random
using Random = System.Random;

namespace HowToFish.ModMenu.Tests;

public class BallisticsTests
{
    // h is pinned because the assertion bound is derived from it: the engine's collision path is
    // the straight spherecast segment from each tick position, which sits up to g*h*h/8 inside the
    // parabola. at g=20, h=1/50 that is exactly 1e-3 m, so doc 06's quoted 1e-3 is the noise floor
    // rather than a margin above it and must not be asserted as a second, independent constant
    private const float Gravity = 20f;
    private const float FixedDelta = 1f / 50f;
    private const float Ceiling = 6f;
    private static float Bound => Gravity * FixedDelta * FixedDelta / 8f + 1e-4f;

    [Fact]
    public void InterceptsAMovingTargetOnTheEnginesOwnIntegrator()
    {
        var random = new Random(1234);
        var solved = 0;
        var worst = 0f;
        var worstUnitError = 0f;

        for (var i = 0; i < 400; i++)
        {
            var aimPoint = new Vector3(Range(random, -60f, 60f), Range(random, -8f, 20f), Range(random, -60f, 60f));
            var velocity = new Vector3(Range(random, -12f, 12f), Range(random, -6f, 6f), Range(random, -12f, 12f));
            var speed = Range(random, 25f, 120f);

            var solution = Ballistics.Solve(Vector3.zero, aimPoint, velocity, speed, Gravity, FixedDelta, Ceiling);
            if (!solution.HasSolution)
                continue;
            solved++;

            worstUnitError = Mathf.Max(worstUnitError, Mathf.Abs(solution.LaunchDirection.magnitude - 1f));
            var meeting = aimPoint + velocity * solution.FlightTime;
            Assert.Equal(meeting.x, solution.InterceptPoint.x, 3);
            worst = Mathf.Max(worst, ClosestApproachToSegmentPath(Vector3.zero, solution.LaunchDirection,
                speed, Gravity, FixedDelta, meeting, Mathf.CeilToInt(solution.FlightTime / FixedDelta) + 3));
        }

        Assert.True(solved >= 300, $"only {solved} of 400 scenarios solved");
        Assert.True(worst < Bound, $"worst closest approach {worst} exceeded {Bound}");
        Assert.True(worstUnitError < 1e-5f, $"launch direction was not unit: worst error {worstUnitError}");
    }

    [Fact]
    public void ZeroGravityReducesToTheClosedForm()
    {
        // |d|^2 = 3600, |v|^2 - s^2 = -2400, d.v = 0, so t = sqrt(3600/2400) = sqrt(1.5)
        var solution = Ballistics.Solve(Vector3.zero, new Vector3(0f, 0f, 60f), new Vector3(10f, 0f, 0f),
            50f, 0f, FixedDelta, Ceiling);
        Assert.True(solution.HasSolution);
        Assert.Equal(Mathf.Sqrt(1.5f), solution.FlightTime, 5);
    }

    [Fact]
    public void StationaryTargetStillPaysTheEnginesDropCorrection()
    {
        var solution = Ballistics.Solve(Vector3.zero, new Vector3(0f, 0f, 60f), Vector3.zero,
            50f, Gravity, FixedDelta, Ceiling);
        Assert.True(solution.HasSolution);
        Assert.Equal(1.2372221f, solution.FlightTime, 4);
        // the crosshair sits above the target, which is what a human does with a lobbed weapon
        Assert.True(solution.LaunchDirection.y > 0f);
    }

    [Fact]
    public void ATargetOutrunningTheProjectileHasNoSolution()
    {
        var solution = Ballistics.Solve(Vector3.zero, new Vector3(0f, 0f, 50f), new Vector3(0f, 0f, 60f),
            30f, 0f, FixedDelta, Ceiling);
        Assert.False(solution.HasSolution);
    }

    [Fact]
    public void DegenerateInputsAreNormalResultsNotExceptions()
    {
        Assert.False(Ballistics.Solve(Vector3.zero, Vector3.zero, Vector3.zero, 50f, Gravity, FixedDelta, Ceiling).HasSolution);
        Assert.False(Ballistics.Solve(Vector3.zero, new Vector3(0f, 0f, 60f), Vector3.zero, 0f, Gravity, FixedDelta, Ceiling).HasSolution);
        Assert.False(Ballistics.Solve(Vector3.zero, new Vector3(0f, 0f, 60f), Vector3.zero, 50f, Gravity, FixedDelta, 0f).HasSolution);
        var nan = new Vector3(float.NaN, 0f, 60f);
        Assert.False(Ballistics.Solve(Vector3.zero, nan, Vector3.zero, 50f, Gravity, FixedDelta, Ceiling).HasSolution);
    }

    [Fact]
    public void NonFiniteScalarsAreRejectedRatherThanMarchedOn()
    {
        // every one of these reaches the solver through an ordering guard that is FALSE for nan
        // (`speed <= 0f`, `ceiling <= 0f`), and a non-finite ceiling then makes the march's
        // `t > ceiling` false forever. the assertion that matters here is that each call RETURNS
        var aimPoint = new Vector3(0f, 0f, 60f);
        foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.False(Ballistics.Solve(Vector3.zero, aimPoint, Vector3.zero, bad, Gravity, FixedDelta, Ceiling).HasSolution);
            Assert.False(Ballistics.Solve(Vector3.zero, aimPoint, Vector3.zero, 50f, Gravity, FixedDelta, bad).HasSolution);
            Assert.False(Ballistics.Solve(Vector3.zero, aimPoint, Vector3.zero, 50f, bad, FixedDelta, Ceiling).HasSolution);
            Assert.False(Ballistics.Solve(Vector3.zero, aimPoint, Vector3.zero, 50f, Gravity, bad, Ceiling).HasSolution);
            Assert.False(Ballistics.Solve(Vector3.zero, aimPoint, new Vector3(bad, 0f, 0f), 50f, Gravity, FixedDelta, Ceiling).HasSolution);
        }
    }

    [Fact]
    public void AnAbsurdlyLargeCeilingStillTerminates()
    {
        // an unreachable target (f > 0 throughout) under a ceiling far past any real flight time is
        // the case that actually marches: the sample cap, not the `t > ceiling` compare, is what
        // bounds it, and the assertion that matters is that the call returns at all
        var unreachable = Ballistics.Solve(Vector3.zero, new Vector3(0f, 0f, 60f),
            new Vector3(200f, 0f, 0f), 50f, Gravity, FixedDelta, 1e9f);
        Assert.False(unreachable.HasSolution);
    }

    [Fact]
    public void SolvingTheContinuousDropFormMissesHigh()
    {
        // passing h = 0 removes the -1/2 g h term from v_eff, which is exactly the textbook
        // 1/2 g t^2 parabola. doc 00 section 3 originally had this sign backwards
        var aimPoint = new Vector3(0f, 0f, 60f);
        const float speed = 50f;
        var naive = Ballistics.Solve(Vector3.zero, aimPoint, Vector3.zero, speed, Gravity, 0f, Ceiling);
        Assert.True(naive.HasSolution);

        var t = naive.FlightTime;
        // the engine's exact discrete height at tick samples, flown along the naive direction
        var engineHeight = naive.LaunchDirection.y * speed * t - 0.5f * Gravity * (t * t - FixedDelta * t);
        var missHigh = engineHeight - aimPoint.y;

        Assert.True(missHigh > 0f, "the naive form must miss high, not low");
        Assert.Equal(0.5f * Gravity * FixedDelta * t, missHigh, 3);
    }

    private static float Range(Random random, float min, float max)
        => min + (float)random.NextDouble() * (max - min);

    // the literal engine loop from projectilemanager.updateprojectilepos: position first, then the
    // gravity kick. distance is measured to the interpolated segment path, never to tick samples -
    // the solved t is not generally a multiple of h, so the nearest sample can sit half a tick from
    // the intercept, which is a full metre at s = 100 m/s
    private static float ClosestApproachToSegmentPath(Vector3 muzzle, Vector3 launchDirection,
        float speed, float gravity, float fixedDelta, Vector3 target, int ticks)
    {
        var position = muzzle;
        var velocity = launchDirection * speed;
        var best = float.MaxValue;
        for (var i = 0; i < ticks; i++)
        {
            var next = position + velocity * fixedDelta;
            best = Mathf.Min(best, PointToSegment(target, position, next));
            position = next;
            velocity += Vector3.down * (gravity * fixedDelta);
        }
        return best;
    }

    private static float PointToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var lengthSquared = ab.sqrMagnitude;
        if (lengthSquared < 1e-12f)
            return (point - a).magnitude;
        var t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / lengthSquared);
        return (point - (a + ab * t)).magnitude;
    }
}
