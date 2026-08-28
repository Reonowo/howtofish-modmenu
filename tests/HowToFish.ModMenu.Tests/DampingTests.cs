using HowToFish.ModMenu.Aim;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class DampingTests
{
    private const float FixedDelta = 1f / 50f;
    private const float Ceiling = 6f;

    [Theory]
    [InlineData(0.1f, 0.8848f)]
    [InlineData(0.2f, 0.7869f)]
    [InlineData(0.5f, 0.5708f)]
    [InlineData(1.0f, 0.3672f)]
    [InlineData(2.0f, 0.1987f)]
    public void HorizonWeightFollowsTheOrnsteinUhlenbeckShrink(float flightTime, float expected)
    {
        // at the default tau = 0.4 s the weight is not a small correction: a crossing target at
        // half a second of flight is led barely over half as far as the intercept solution says
        Assert.Equal(expected, Ballistics.HorizonWeight(flightTime, 0.4f), 4);
    }

    [Fact]
    public void HorizonWeightApproachesOneAsTrustGrows()
    {
        Assert.True(Ballistics.HorizonWeight(1f, 1e6f) > 0.9999f);
        Assert.Equal(1f, Ballistics.HorizonWeight(0f, 0.4f), 5);
    }

    [Fact]
    public void TheDampedSolveIsASecondSolveSoItStaysConsistent()
    {
        var aimPoint = new Vector3(30f, 2f, 40f);
        var velocity = new Vector3(-14f, 0f, 10f);
        const float speed = 60f;
        const float gravity = 20f;
        const float trust = 0.4f;

        var damped = Ballistics.SolveDamped(Vector3.zero, aimPoint, velocity, speed, gravity,
            FixedDelta, Ceiling, trust);
        Assert.True(damped.HasSolution);

        // |r| = s t still holds, so the reported flight time, the launch direction and the gate
        // all agree; the lead is short because the velocity fed to the second solve is de-rated
        Assert.Equal(1f, damped.LaunchDirection.magnitude, 4);

        var undamped = Ballistics.Solve(Vector3.zero, aimPoint, velocity, speed, gravity, FixedDelta, Ceiling);
        var weight = Ballistics.HorizonWeight(undamped.FlightTime, trust);
        var expected = Ballistics.Solve(Vector3.zero, aimPoint, velocity * weight, speed, gravity,
            FixedDelta, Ceiling);
        Assert.Equal(expected.FlightTime, damped.FlightTime, 5);
        Assert.Equal(expected.InterceptPoint.x, damped.InterceptPoint.x, 4);
    }

    [Fact]
    public void ZeroLeadStillCarriesTheIntegratorBias()
    {
        // leadtargets off passes vector3.zero as the velocity; the 1/2 g h term is a property of
        // the engine's integrator, not of the target's intentions, and must survive
        var aimPoint = new Vector3(0f, 0f, 60f);
        var withBias = Ballistics.Solve(Vector3.zero, aimPoint, Vector3.zero, 50f, 20f, FixedDelta, Ceiling);
        var withoutBias = Ballistics.Solve(Vector3.zero, aimPoint, Vector3.zero, 50f, 20f, 0f, Ceiling);
        Assert.True(withBias.HasSolution && withoutBias.HasSolution);
        Assert.True(Mathf.Abs(withBias.FlightTime - withoutBias.FlightTime) > 1e-4f,
            "the two solves must differ, or the bias term was dropped");
        Assert.True(withBias.LaunchDirection.y < withoutBias.LaunchDirection.y,
            "removing the 1/2 g h bias must aim higher, which is the bug it exists to prevent");
    }

    [Fact]
    public void ARecedingTargetIsRejectedOnTheInterceptPointNotItsCurrentPosition()
    {
        // current position 50 m is inside 0.9 * 80 = 72 m; the intercept at 83.33 m is not
        const float maxRange = 80f;
        const float fraction = 0.9f;
        var aimPoint = new Vector3(0f, 0f, 50f);
        var solution = Ballistics.Solve(Vector3.zero, aimPoint, new Vector3(0f, 0f, 40f), 100f, 0f,
            FixedDelta, Ceiling);

        Assert.True(solution.HasSolution);
        Assert.True(aimPoint.magnitude < fraction * maxRange, "the pre-filter would pass this target");
        Assert.Equal(83.3333f, solution.InterceptPoint.z, 2);
        Assert.False(Ballistics.IsReachable(solution, Vector3.zero, maxRange, fraction, float.NegativeInfinity));
    }

    [Fact]
    public void ADivingTargetIsRejectedOnTheInterceptPointsDepth()
    {
        // water height 0 gives a retirement plane at -0.5; a 0.25 m margin puts the floor at -0.25
        const float waterFloor = -0.25f;
        var muzzle = new Vector3(0f, 10f, 0f);
        var aimPoint = new Vector3(0f, 2f, 30f);
        var solution = Ballistics.Solve(muzzle, aimPoint, new Vector3(0f, -6f, 0f), 60f, 0f,
            FixedDelta, Ceiling);

        Assert.True(solution.HasSolution);
        Assert.True(aimPoint.y > waterFloor, "the pre-filter would pass this target");
        Assert.True(solution.InterceptPoint.y < waterFloor);
        Assert.False(Ballistics.IsReachable(solution, muzzle, 1000f, 1f, waterFloor));
    }

    [Fact]
    public void AReachableSolutionPassesBothHalves()
    {
        var solution = Ballistics.Solve(Vector3.zero, new Vector3(0f, 0f, 50f), Vector3.zero, 100f, 0f,
            FixedDelta, Ceiling);
        Assert.True(Ballistics.IsReachable(solution, Vector3.zero, 300f, 0.9f, -0.25f));
        Assert.False(Ballistics.IsReachable(InterceptSolution.None, Vector3.zero, 300f, 0.9f, -0.25f));
    }
}
