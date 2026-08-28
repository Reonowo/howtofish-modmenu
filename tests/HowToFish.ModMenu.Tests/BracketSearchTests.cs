using HowToFish.ModMenu.Aim;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

// the four topologies the march can meet, plus the two counterexamples that motivate resolving
// local minima chronologically instead of trusting the first sampled f < 0
public class BracketSearchTests
{
    private const float FixedDelta = 0.02f;
    private const float Ceiling = 6f;

    private static InterceptSolution Solve(Vector3 d, Vector3 v, float speed, float gravity)
        => Ballistics.Solve(Vector3.zero, d, v, speed, gravity, FixedDelta, Ceiling);

    [Fact]
    public void AnEarlyTangencyIsReturnedRatherThanTheLateNegativeWell()
    {
        // f has a near-double root at t ~ 0.1086 that the 0.02 march steps over: f(0.10) = +0.037
        // and f(0.12) = +0.066. marching to the first negative sample instead finds t ~ 3.19, a
        // flight time 29x too long with the lead and drop to match
        var solution = Solve(new Vector3(0.201614f, 2.105467f, 1.321757f),
            new Vector3(15.908266f, -26.888638f, -3.799107f), 20.893786f, 8.316818f);
        Assert.True(solution.HasSolution);
        Assert.True(solution.FlightTime < 0.5f, $"returned the late root: {solution.FlightTime}");
        Assert.Equal(0.10856f, solution.FlightTime, 2);
    }

    [Fact]
    public void ANonRootEarlyMinimumDoesNotAbortTheSearch()
    {
        // minimum at t = 0.60 with f = 106.61 against a tolerance of 0.0928; the genuine root is
        // at 1.3653. treating a non-root minimum as a global failure is a live bug
        var solution = Solve(new Vector3(-6.726254f, 16.337339f, 2.440323f),
            new Vector3(-22.426604f, -37.713748f, -13.445141f), 30.468446f, 28.389939f);
        Assert.True(solution.HasSolution);
        Assert.Equal(1.3653463f, solution.FlightTime, 4);
    }

    [Fact]
    public void TwoPositiveRootsReturnTheSmaller()
    {
        // roots 1.5365625 and 3.2424386
        var solution = Solve(new Vector3(30f, 2f, 40f), new Vector3(-14f, 0f, 10f), 40f, 20f);
        Assert.True(solution.HasSolution);
        Assert.Equal(1.5365625f, solution.FlightTime, 4);
    }

    [Fact]
    public void ANegativeWellNarrowerThanTheMarchStepIsNotSkipped()
    {
        // roots 2.2292420 and 2.2342420: a 0.005 s well inside a 0.02 s march. the golden-section
        // refinement lands negative and the newton/bisection path rescues it
        var solution = Solve(new Vector3(30f, 2f, 40f), new Vector3(-14f, 0f, 10f), 36.189010046f, 20f);
        Assert.True(solution.HasSolution);
        Assert.Equal(2.2292420f, solution.FlightTime, 3);
    }

    [Fact]
    public void ATangencyAtTheReachabilityBoundaryIsAccepted()
    {
        // the two roots coalesce at 2.2317406 and f touches zero without going negative, so there
        // is no sign-changing bracket anywhere and the running-minimum rule is the only way in
        var solution = Solve(new Vector3(30f, 2f, 40f), new Vector3(-14f, 0f, 10f), 36.188975579f, 20f);
        Assert.True(solution.HasSolution);
        Assert.Equal(2.2317406f, solution.FlightTime, 2);
    }

    [Fact]
    public void JustPastTheBoundaryReportsNoSolutionRatherThanBisectingSameSignedEndpoints()
    {
        // f > 0 throughout: [0, ceiling] is an interval, never a bracket, and handing its two
        // positive endpoints to bisection would be a bug rather than a safeguard
        var solution = Solve(new Vector3(30f, 2f, 40f), new Vector3(-14f, 0f, 10f), 36.152786604f, 20f);
        Assert.False(solution.HasSolution);
    }

    [Fact]
    public void ASolutionPastTheSearchCeilingIsNotReturned()
    {
        var reachable = Solve(new Vector3(30f, 2f, 40f), new Vector3(-14f, 0f, 10f), 40f, 20f);
        Assert.True(reachable.HasSolution);
        var clipped = Ballistics.Solve(Vector3.zero, new Vector3(30f, 2f, 40f), new Vector3(-14f, 0f, 10f),
            40f, 20f, FixedDelta, 1f);
        Assert.False(clipped.HasSolution);
    }
}
