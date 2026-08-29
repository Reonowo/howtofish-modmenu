using System;
using HowToFish.ModMenu.Aim;
using UnityEngine;
using Xunit;
// the referenced UnityEngine.dll + UnityEngine.CoreModule.dll both bring UnityEngine.Random into
// scope alongside System.Random, which the brief's bare "Random" cannot resolve (CS0104) - not
// present in the brief's own listing, added here purely to disambiguate to the intended System.Random
using Random = System.Random;

namespace HowToFish.ModMenu.Tests;

public class SilentAimTests
{
    private static readonly Vector3 From = new Vector3(0.3f, -0.1f, 1f).normalized;
    private static readonly Vector3 To = new Vector3(-0.4f, 0.25f, 1f).normalized;

    [Fact]
    public void RedirectingTheAxisLandsExactlyOnTheTarget()
    {
        // the defining property: the cone's own axis, at the projectile's speed, comes out as the
        // launch direction at the same speed
        const float speed = 42.5f;
        var result = SilentAim.Redirect(From, To, From * speed);
        Assert.Equal(To.x * speed, result.x, 4);
        Assert.Equal(To.y * speed, result.y, 4);
        Assert.Equal(To.z * speed, result.z, 4);
    }

    [Fact]
    public void MagnitudeIsPreserved()
    {
        var random = new Random(20260828);
        for (var i = 0; i < 200; i++)
        {
            var v = RandomVector(random, 0.5f, 60f);
            var result = SilentAim.Redirect(From, To, v);
            // a relative tolerance, not a fixed decimal count: these magnitudes span 0.5 to 60
            // while the float32 noise of the rodrigues round trip scales with them, so an absolute
            // 3-decimal check straddles its own rounding cusp on a sample near 26.36950
            Assert.True(Mathf.Abs(result.magnitude - v.magnitude) <= 1e-5f * v.magnitude,
                $"magnitude {result.magnitude} differs from {v.magnitude}");
        }
    }

    [Fact]
    public void TheSpreadConeIsPreservedRatherThanRemoved()
    {
        // this is the property that makes "spread is preserved, not removed" true: every pellet
        // keeps its own offset from the axis and only the axis moves
        var random = new Random(875321);
        for (var i = 0; i < 200; i++)
        {
            var pellet = RandomOnCone(random, From, 12f) * 30f;
            var before = AimMath.AngleBetween(pellet, From);
            var after = AimMath.AngleBetween(SilentAim.Redirect(From, To, pellet), To);
            Assert.Equal(before, after, 2);
        }
    }

    [Fact]
    public void DegenerateInputsReturnTheVelocityUnchanged()
    {
        var v = new Vector3(1f, 2f, 3f);
        // parallel: no unique rotation axis, and nothing to correct anyway
        Assert.Equal(v, SilentAim.Redirect(From, From, v));
        // antiparallel: no unique rotation axis at all
        Assert.Equal(v, SilentAim.Redirect(From, -From, v));
        // zero-length: unity's managed normalized returns zero, so the cross product vanishes
        Assert.Equal(v, SilentAim.Redirect(Vector3.zero, To, v));
        Assert.Equal(v, SilentAim.Redirect(From, Vector3.zero, v));
    }

    [Fact]
    public void NonFiniteInputsFailClosed()
    {
        var v = new Vector3(1f, 2f, 3f);
        var nan = new Vector3(float.NaN, 0f, 1f);
        var infinite = new Vector3(float.PositiveInfinity, 0f, 1f);
        Assert.Equal(v, SilentAim.Redirect(nan, To, v));
        Assert.Equal(v, SilentAim.Redirect(From, nan, v));
        // asserted component-wise rather than with assert.equal: unity's vector3.equals compares
        // with ==, and ieee-754 makes nan != nan, so comparing two nan-carrying vectors can never
        // pass however correct redirect is. the property under test is that v comes back unchanged
        var returned = SilentAim.Redirect(From, To, nan);
        Assert.True(float.IsNaN(returned.x));
        Assert.Equal(nan.y, returned.y, 4);
        Assert.Equal(nan.z, returned.z, 4);
        Assert.Equal(v, SilentAim.Redirect(infinite, To, v));
    }

    [Fact]
    public void RedirectDegreesIsTheAngleBetweenTheTwoDirections()
    {
        Assert.Equal(90f, SilentAim.RedirectDegrees(Vector3.forward, Vector3.up), 3);
        Assert.Equal(0f, SilentAim.RedirectDegrees(Vector3.forward, Vector3.forward * 5f), 3);
        Assert.Equal(180f, SilentAim.RedirectDegrees(Vector3.forward, Vector3.back), 3);
    }

    [Fact]
    public void TheCapIsClampedWhereItIsRead()
    {
        // setting<t>.bind passes no acceptablevaluerange, so a hand-edited cfg reaches this with
        // anything at all - including a value that puts the antiparallel case back in reach
        Assert.Equal(45f, SilentAim.ClampMaxRedirect(45f), 4);
        Assert.Equal(SilentAim.MinRedirectDegrees, SilentAim.ClampMaxRedirect(0f), 4);
        Assert.Equal(SilentAim.MinRedirectDegrees, SilentAim.ClampMaxRedirect(-180f), 4);
        Assert.Equal(SilentAim.MaxRedirectDegrees, SilentAim.ClampMaxRedirect(180f), 4);
        Assert.Equal(SilentAim.MaxRedirectDegrees, SilentAim.ClampMaxRedirect(float.PositiveInfinity), 4);
        Assert.Equal(SilentAim.MinRedirectDegrees, SilentAim.ClampMaxRedirect(float.NegativeInfinity), 4);
        // mathf.clamp leaves nan alone, so the nan case needs its own branch and its own test
        Assert.Equal(SilentAim.MinRedirectDegrees, SilentAim.ClampMaxRedirect(float.NaN), 4);
    }

    // every field set to a value that passes, so each test below flips exactly one thing
    private static SilentShotInputs Shootable() => new SilentShotInputs
    {
        HasWeapon = true,
        HasLock = true,
        HasSolution = true,
        RedirectDegrees = 12f,
        MaxRedirectDegrees = 45f,
        WeaponBusy = false,
        AlreadyFiredThisFrame = false,
        ComponentsPresent = true,
        BarrelClipping = false,
    };

    [Fact]
    public void AFullyValidRequestTakesTheShot()
    {
        Assert.Equal(SilentShotOutcome.Corrected, SilentAim.DecideShot(Shootable()));
    }

    [Fact]
    public void EachMissingPreconditionRefusesWithItsOwnReason()
    {
        var noWeapon = Shootable();
        noWeapon.HasWeapon = false;
        Assert.Equal(SilentShotOutcome.RefusedNoWeapon, SilentAim.DecideShot(noWeapon));

        var noLock = Shootable();
        noLock.HasLock = false;
        Assert.Equal(SilentShotOutcome.RefusedNoLock, SilentAim.DecideShot(noLock));

        var noSolution = Shootable();
        noSolution.HasSolution = false;
        Assert.Equal(SilentShotOutcome.RefusedNoSolution, SilentAim.DecideShot(noSolution));

        var busy = Shootable();
        busy.WeaponBusy = true;
        Assert.Equal(SilentShotOutcome.RefusedWeaponBusy, SilentAim.DecideShot(busy));

        var missing = Shootable();
        missing.ComponentsPresent = false;
        Assert.Equal(SilentShotOutcome.RefusedMissingComponent, SilentAim.DecideShot(missing));

        var clipping = Shootable();
        clipping.BarrelClipping = true;
        Assert.Equal(SilentShotOutcome.RefusedClipping, SilentAim.DecideShot(clipping));
    }

    [Fact]
    public void AShotAlreadyFiredThisFrameRefusesEvenThoughTheWeaponReadsReady()
    {
        // the no-cooldown feature prefixes weapon.hascooldown and forces it false, so "the weapon
        // is on cooldown, therefore it already fired" is wrong whenever that feature is on. this
        // is the recorded fact that replaces that inference
        var inputs = Shootable();
        inputs.AlreadyFiredThisFrame = true;
        inputs.WeaponBusy = false;
        Assert.Equal(SilentShotOutcome.RefusedAlreadyFired, SilentAim.DecideShot(inputs));
    }

    [Fact]
    public void TheCapBoundaryIsInclusive()
    {
        var atCap = Shootable();
        atCap.RedirectDegrees = 45f;
        atCap.MaxRedirectDegrees = 45f;
        Assert.Equal(SilentShotOutcome.Corrected, SilentAim.DecideShot(atCap));

        var justOver = Shootable();
        justOver.RedirectDegrees = 45.01f;
        justOver.MaxRedirectDegrees = 45f;
        Assert.Equal(SilentShotOutcome.RefusedOverCap, SilentAim.DecideShot(justOver));
    }

    [Fact]
    public void TheCapIsClampedInsideTheDecisionToo()
    {
        // a hand-edited cfg reaches decideshot, not just the slider, so 180 must not authorise a
        // 120-degree bend and 0 must not refuse every shot outright
        var wideCfg = Shootable();
        wideCfg.RedirectDegrees = 120f;
        wideCfg.MaxRedirectDegrees = 180f;
        Assert.Equal(SilentShotOutcome.RefusedOverCap, SilentAim.DecideShot(wideCfg));

        var zeroCfg = Shootable();
        zeroCfg.RedirectDegrees = 0.5f;
        zeroCfg.MaxRedirectDegrees = 0f;
        Assert.Equal(SilentShotOutcome.Corrected, SilentAim.DecideShot(zeroCfg));
    }

    [Fact]
    public void ANonFiniteRedirectAngleRefuses()
    {
        var inputs = Shootable();
        inputs.RedirectDegrees = float.NaN;
        Assert.Equal(SilentShotOutcome.RefusedOverCap, SilentAim.DecideShot(inputs));
    }

    [Fact]
    public void TheTwoSteadyStateRefusalsRecordOnlyOnTheEdgeFrame()
    {
        // a held key spends most of its frames on cooldown, so recording weaponbusy every frame
        // would occupy the overlay's single last-shot slot roughly nine frames in ten and hide the
        // corrected shot that actually went out
        Assert.True(SilentAim.ShouldRecord(SilentShotOutcome.RefusedWeaponBusy, isInitialPress: true));
        Assert.False(SilentAim.ShouldRecord(SilentShotOutcome.RefusedWeaponBusy, isInitialPress: false));
        Assert.True(SilentAim.ShouldRecord(SilentShotOutcome.RefusedAlreadyFired, isInitialPress: true));
        Assert.False(SilentAim.ShouldRecord(SilentShotOutcome.RefusedAlreadyFired, isInitialPress: false));
    }

    [Fact]
    public void EveryOtherOutcomeRecordsOnSustainedFramesToo()
    {
        // driven off the enum rather than a hand-written list, so an outcome added later cannot
        // inherit the suppression by being forgotten here
        foreach (SilentShotOutcome outcome in Enum.GetValues(typeof(SilentShotOutcome)))
        {
            if (outcome == SilentShotOutcome.RefusedWeaponBusy || outcome == SilentShotOutcome.RefusedAlreadyFired)
                continue;
            Assert.True(SilentAim.ShouldRecord(outcome, isInitialPress: false),
                $"{outcome} should record on a sustained frame");
            Assert.True(SilentAim.ShouldRecord(outcome, isInitialPress: true),
                $"{outcome} should record on the edge frame");
        }
    }

    [Fact]
    public void LosingTheLockOrWalkingPastTheCapStillOverwritesMidBurst()
    {
        // these two are why a burst stopped, which is the one moment the report has something to
        // say - so they are deliberately not suppressed. stated as its own test because it is the
        // rule's least obvious half
        Assert.True(SilentAim.ShouldRecord(SilentShotOutcome.RefusedNoLock, isInitialPress: false));
        Assert.True(SilentAim.ShouldRecord(SilentShotOutcome.RefusedOverCap, isInitialPress: false));
    }

    [Fact]
    public void ARefusalBeforeTheClippingBranchIgnoresTheClippingFields()
    {
        // the invariant aimbotfeature relies on to skip a real physics.raycast on the frames a
        // held key spends on cooldown or with no lock: neither componentspresent nor barrelclipping
        // can change the outcome once an earlier branch has already refused
        var busy = Shootable();
        busy.WeaponBusy = true;
        busy.ComponentsPresent = false;
        busy.BarrelClipping = true;
        Assert.Equal(SilentShotOutcome.RefusedWeaponBusy, SilentAim.DecideShot(busy));

        var noLock = Shootable();
        noLock.HasLock = false;
        noLock.ComponentsPresent = false;
        noLock.BarrelClipping = true;
        Assert.Equal(SilentShotOutcome.RefusedNoLock, SilentAim.DecideShot(noLock));
    }

    private static Vector3 RandomVector(Random random, float minMagnitude, float maxMagnitude)
    {
        var direction = new Vector3(
            (float)(random.NextDouble() * 2.0 - 1.0),
            (float)(random.NextDouble() * 2.0 - 1.0),
            (float)(random.NextDouble() * 2.0 - 1.0));
        if (direction.sqrMagnitude < 1e-6f)
            direction = Vector3.forward;
        var magnitude = minMagnitude + (float)random.NextDouble() * (maxMagnitude - minMagnitude);
        return direction.normalized * magnitude;
    }

    // a vector at exactly `halfAngle` degrees off `axis`, at a random roll around it
    private static Vector3 RandomOnCone(Random random, Vector3 axis, float halfAngle)
    {
        var unit = axis.normalized;
        var reference = Mathf.Abs(unit.y) < 0.9f ? Vector3.up : Vector3.right;
        var right = Vector3.Cross(unit, reference).normalized;
        var up = Vector3.Cross(right, unit);
        var roll = (float)(random.NextDouble() * 2.0 * Math.PI);
        var radial = right * Mathf.Cos(roll) + up * Mathf.Sin(roll);
        var theta = halfAngle * Mathf.Deg2Rad;
        return unit * Mathf.Cos(theta) + radial * Mathf.Sin(theta);
    }
}
