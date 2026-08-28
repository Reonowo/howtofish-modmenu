using HowToFish.ModMenu.Aim;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class AimChannelsTests
{
    private const float Sharpness = 10f;
    private const float MaxTurnSpeed = 1000f;

    [Fact]
    public void AssistIsFrameRateIndependent()
    {
        // the known-bad alternative is a per-frame lerp, which closes twice as much error at 120 fps
        // as at 60. one 16 ms step must leave the same residual as two 8 ms steps
        var single = new Vector2(1f, 0f);
        single -= AimChannels.Assist(single, 0.016f, Sharpness, MaxTurnSpeed, 0f);

        var doubled = new Vector2(1f, 0f);
        doubled -= AimChannels.Assist(doubled, 0.008f, Sharpness, MaxTurnSpeed, 0f);
        doubled -= AimChannels.Assist(doubled, 0.008f, Sharpness, MaxTurnSpeed, 0f);

        Assert.Equal(single.x, doubled.x, 5);
    }

    [Fact]
    public void AssistHonoursTheTurnSpeedCap()
    {
        const float deltaTime = 0.016f;
        var delta = AimChannels.Assist(new Vector2(180f, 0f), deltaTime, Sharpness, 90f, 0f);
        Assert.Equal(90f * deltaTime, delta.magnitude, 4);
    }

    [Fact]
    public void ManualLookAtFullMagnitudeSuppressesTheChannelExactly()
    {
        Assert.Equal(Vector2.zero, AimChannels.Assist(new Vector2(30f, 12f), 0.016f, Sharpness, MaxTurnSpeed, 1f));
        Assert.Equal(Vector2.zero, AimChannels.Assist(new Vector2(30f, 12f), 0.016f, Sharpness, MaxTurnSpeed, 4f));
    }

    [Fact]
    public void ManualLookScalesProportionallyBelowOne()
    {
        var full = AimChannels.Assist(new Vector2(1f, 0f), 0.016f, Sharpness, MaxTurnSpeed, 0f);
        var half = AimChannels.Assist(new Vector2(1f, 0f), 0.016f, Sharpness, MaxTurnSpeed, 0.5f);
        Assert.Equal(full.x * 0.5f, half.x, 6);
    }

    [Fact]
    public void NonFiniteChannelInputFailsClosedRatherThanPoisoningTheCamera()
    {
        // the sliders declare a range but the framework binds a cfg value verbatim, so a
        // hand-edited nan reaches the channel. it must never leave one: the delta is added to
        // playercamera._rot, and a nan _rot is unrecoverable by any later finite input
        var error = new Vector2(10f, -4f);
        foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.Equal(Vector2.zero, AimChannels.Assist(error, 0.016f, bad, 1000f, 0f));
            Assert.Equal(Vector2.zero, AimChannels.Assist(error, 0.016f, 10f, bad, 0f));
            Assert.Equal(Vector2.zero, AimChannels.Assist(error, 0.016f, 10f, 1000f, bad));
            Assert.Equal(Vector2.zero, AimChannels.Assist(error, bad, 10f, 1000f, 0f));
            Assert.Equal(Vector2.zero, AimChannels.Assist(new Vector2(bad, 0f), 0.016f, 10f, 1000f, 0f));
            Assert.Equal(Vector2.zero, AimChannels.Snap(new Vector2(bad, 0f)));
            Assert.Equal(Vector2.zero, AimChannels.Step(AimStyle.Assist, error, 0.016f, bad, 1000f, 0f));
        }
    }

    [Fact]
    public void SnapReturnsTheWholeErrorUncapped()
    {
        var error = new Vector2(37f, -12f);
        Assert.Equal(error, AimChannels.Snap(error));
        Assert.Equal(error, AimChannels.Step(AimStyle.Snap, error, 0.016f, Sharpness, 1f, 0f));
    }

    [Fact]
    public void StepDispatchesToTheSelectedChannel()
    {
        var error = new Vector2(1f, 0f);
        var viaStep = AimChannels.Step(AimStyle.Assist, error, 0.016f, Sharpness, MaxTurnSpeed, 0f);
        var direct = AimChannels.Assist(error, 0.016f, Sharpness, MaxTurnSpeed, 0f);
        Assert.Equal(direct.x, viaStep.x, 6);
    }
}
