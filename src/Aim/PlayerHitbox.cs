using UnityEngine;

namespace HowToFish.ModMenu.Aim;

/// <summary>
/// The remote player body's collider geometry, as offsets from <c>OtherPlayer.Transform.position</c>.
/// </summary>
// stage a left this as open item 1 - "whether otherplayer.transform.position sits at the feet or
// the centre is not determinable from source" - and defaulted the aim offset to 1.0 m. it is not
// determinable from the decompiled c#, but it is from the serialized prefab: in
// sharedassets0.assets the playerholder/otherplayer gameobject carries
// capsulecollider(height 1.7, radius 0.375, centre (0,0,0), direction y) and its 'character' child,
// the visible model's root, sits at localposition y = -0.85. the transform is therefore the capsule
// *centre*, and the 1.0 m default aimed 0.15 m over the top of the hitbox - a structural miss, not
// a tuning problem. every number here is read off that prefab
public static class PlayerHitbox
{
    /// <summary>Capsule height on the shipped prefab, in metres.</summary>
    public const float StandingHeight = 1.7f;

    /// <summary>Serialized <c>PlayerMovement._crouchHeightMulti</c>.</summary>
    public const float CrouchHeightMultiplier = 0.85f;

    /// <summary>Top of the capsule. Crouching does not move it.</summary>
    // otherplayer.cs:189-195 shrinks _col.height and raises _col.center by half the loss, which
    // pins the top and lifts the floor instead
    public const float TopOffset = StandingHeight * 0.5f;

    /// <summary>Bottom of the capsule while standing.</summary>
    public const float StandingBottomOffset = -TopOffset;

    /// <summary>Bottom of the capsule while fully crouched - the tighter of the two floors.</summary>
    public const float CrouchedBottomOffset = TopOffset - StandingHeight * CrouchHeightMultiplier;

    /// <summary>Eye height: the 'CamProxy' child, which is a remote player's <c>CamObject</c>.</summary>
    public const float EyeOffset = 0.7f;

    /// <summary>Where the game hangs its own nametag canvas.</summary>
    // 'character' sits at -0.85 with localscale 1.25 and carries 'otherplayercanvasholder' at a
    // local y of 1.6, so the canvas resolves to -0.85 + 1.25 * 1.6
    public const float NameTagOffset = 1.15f;

    /// <summary>
    /// Forces a configured aim height offset into the band that is inside the capsule in either
    /// posture.
    /// </summary>
    // the slider's range is ui-only, exactly as with silentaim.clampmaxredirect: setting<t>.bind
    // passes no acceptablevaluerange, so a cfg written before this was measured still holds the old
    // 1.0 and would keep aiming over the target's head after a change of default alone
    public static float ClampHeightOffset(float offset)
    {
        // mathf.clamp compares with < and >, both false against nan, so nan passes straight through
        // it and needs its own branch
        if (float.IsNaN(offset))
            return 0f;
        return Mathf.Clamp(offset, CrouchedBottomOffset, TopOffset);
    }
}
