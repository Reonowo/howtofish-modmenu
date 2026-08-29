using HowToFish.ModMenu.Aim;
using Xunit;

namespace HowToFish.ModMenu.Tests;

// the constants are measured off the shipped prefab, so these are regression pins on the
// measurement as much as on the clamp: if someone "rounds" one, the geometry stops describing the
// capsule and the aimbot silently goes back to shooting over heads
public class PlayerHitboxTests
{
    [Fact]
    public void StandingCapsuleIsCentredOnTheTransform()
    {
        Assert.Equal(0.85f, PlayerHitbox.TopOffset, 4);
        Assert.Equal(-0.85f, PlayerHitbox.StandingBottomOffset, 4);
    }

    [Fact]
    public void CrouchingRaisesTheFloorAndLeavesTheTopAlone()
    {
        // _crouchheightmulti 0.85 shrinks 1.7 to 1.445, and otherplayer.cs raises _col.center by
        // half the loss, so only the bottom moves
        Assert.Equal(-0.595f, PlayerHitbox.CrouchedBottomOffset, 4);
    }

    [Fact]
    public void EyeOffsetIsTheCamProxyAndSitsInsideBothCapsules()
    {
        Assert.Equal(0.7f, PlayerHitbox.EyeOffset, 4);
        Assert.InRange(PlayerHitbox.EyeOffset, PlayerHitbox.CrouchedBottomOffset, PlayerHitbox.TopOffset);
    }

    [Fact]
    public void NameTagOffsetMatchesWhereTheGameHangsItsOwn()
    {
        // pinned to the measurement, not merely to "above the head": the bug this replaced was 2.1,
        // which clears the capsule top just as happily as the correct 1.15 does
        Assert.Equal(1.15f, PlayerHitbox.NameTagOffset, 4);
        // and it is the one offset that is meant to sit outside the hitbox
        Assert.True(PlayerHitbox.NameTagOffset > PlayerHitbox.TopOffset);
    }

    [Theory]
    // the value every cfg written before the prefab was measured still holds
    [InlineData(1f, 0.85f)]
    [InlineData(2.5f, 0.85f)]
    [InlineData(-5f, -0.595f)]
    [InlineData(0f, 0f)]
    [InlineData(0.7f, 0.7f)]
    public void ClampHeightOffsetKeepsTheAimPointInsideTheCapsule(float offset, float expected)
        => Assert.Equal(expected, PlayerHitbox.ClampHeightOffset(offset), 4);

    [Fact]
    public void ClampHeightOffsetSendsNanToTheCentre()
    {
        // mathf.clamp compares with < and >, both false against nan, so an unguarded clamp would
        // pass nan through and spawn a projectile that never retires
        Assert.Equal(0f, PlayerHitbox.ClampHeightOffset(float.NaN));
        Assert.Equal(0.85f, PlayerHitbox.ClampHeightOffset(float.PositiveInfinity), 4);
        Assert.Equal(-0.595f, PlayerHitbox.ClampHeightOffset(float.NegativeInfinity), 4);
    }
}
