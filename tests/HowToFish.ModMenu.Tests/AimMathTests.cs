using HowToFish.ModMenu.Aim;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class AimMathTests
{
    private static void AssertClose(Vector3 expected, Vector3 actual, float tolerance = 1e-4f)
        => Assert.True((expected - actual).magnitude < tolerance, $"expected {expected}, got {actual}");

    [Fact]
    public void EulerToDirectionMatchesTheUnambiguousAxisCases()
    {
        AssertClose(Vector3.right, AimMath.EulerToDirection(0f, 90f));
        AssertClose(Vector3.up, AimMath.EulerToDirection(-90f, 0f));
        AssertClose(Vector3.forward, AimMath.EulerToDirection(0f, 0f));
        AssertClose(Vector3.down, AimMath.EulerToDirection(90f, 0f));
        AssertClose(Vector3.back, AimMath.EulerToDirection(0f, 180f));
        AssertClose(Vector3.left, AimMath.EulerToDirection(0f, -90f));
    }

    [Fact]
    public void DirectionToEulerMatchesTheUnambiguousAxisCases()
    {
        AimMath.DirectionToEuler(Vector3.right, out var pitch, out var yaw);
        Assert.Equal(0f, pitch, 4);
        Assert.Equal(90f, yaw, 4);

        AimMath.DirectionToEuler(Vector3.up, out pitch, out yaw);
        Assert.Equal(-90f, pitch, 4);

        AimMath.DirectionToEuler(Vector3.forward, out pitch, out yaw);
        Assert.Equal(0f, pitch, 4);
        Assert.Equal(0f, yaw, 4);
    }

    [Fact]
    public void RoundTripsAcrossTheWholeSphere()
    {
        // fibonacci sphere: 512 near-uniform directions including both poles
        const int count = 512;
        for (var i = 0; i < count; i++)
        {
            var y = 1f - 2f * i / (count - 1f);
            var radius = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
            var theta = i * 2.39996323f;
            var direction = new Vector3(Mathf.Cos(theta) * radius, y, Mathf.Sin(theta) * radius).normalized;

            AimMath.DirectionToEuler(direction, out var pitch, out var yaw);
            AssertClose(direction, AimMath.EulerToDirection(pitch, yaw));
        }
    }

    [Fact]
    public void YawStaysInsideTheWrapRange()
    {
        // atan2 output feeds mathf.deltaangle, which is only well behaved on (-180, 180]
        for (var degrees = -350f; degrees <= 350f; degrees += 7f)
        {
            var direction = AimMath.EulerToDirection(0f, degrees);
            AimMath.DirectionToEuler(direction, out _, out var yaw);
            Assert.InRange(yaw, -180.0001f, 180.0001f);
            Assert.Equal(0f, Mathf.DeltaAngle(degrees, yaw), 3);
        }
    }

    [Fact]
    public void AngleBetweenIsUnsignedDegrees()
    {
        Assert.Equal(0f, AimMath.AngleBetween(Vector3.forward, Vector3.forward), 4);
        Assert.Equal(90f, AimMath.AngleBetween(Vector3.forward, Vector3.right), 4);
        Assert.Equal(180f, AimMath.AngleBetween(Vector3.forward, Vector3.back), 3);
        Assert.Equal(0f, AimMath.AngleBetween(Vector3.zero, Vector3.forward), 4);
    }
}
