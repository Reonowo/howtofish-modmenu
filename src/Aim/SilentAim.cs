using UnityEngine;

namespace HowToFish.ModMenu.Aim;

/// <summary>What happened to the last shot silent aim had an opinion about.</summary>
// one enum for both halves: decideshot returns it for press-to-fire, and the hold path records
// the two uncorrected cases directly, so the overlay reads a single vocabulary
public enum SilentShotOutcome
{
    None = 0,
    Corrected,
    UncorrectedOverCap,
    UncorrectedClipping,
    UncorrectedNoSolution,
    RefusedNoWeapon,
    RefusedNoLock,
    RefusedNoSolution,
    RefusedOverCap,
    RefusedWeaponBusy,
    RefusedAlreadyFired,
    RefusedMissingComponent,
    RefusedClipping,
}

/// <summary>Everything the press-to-fire decision reads, flattened out of Unity.</summary>
public struct SilentShotInputs
{
    public bool HasWeapon;
    public bool HasLock;
    public bool HasSolution;
    public float RedirectDegrees;
    public float MaxRedirectDegrees;
    /// <summary>Shoot()'s own guard: cooldown, reloading, or zero ammo.</summary>
    public bool WeaponBusy;
    /// <summary>Recorded, never inferred from cooldown - No Cooldown suppresses that side effect.</summary>
    public bool AlreadyFiredThisFrame;
    /// <summary>
    /// Attachments, FirePoint, Holder and Holder.CamObject are all present, and this frame was
    /// worth the clipping test - false whenever an earlier refusal made that test unnecessary,
    /// regardless of whether the components themselves are actually there.
    /// </summary>
    public bool ComponentsPresent;
    public bool BarrelClipping;
}

// the shot-side half of the aimbot: everything here is a pure function of vectors and floats, so
// it is unit-tested outside a unity player exactly as the rest of src/aim is
public static class SilentAim
{
    public const float MinRedirectDegrees = 1f;
    public const float MaxRedirectDegrees = 90f;

    /// <summary>
    /// Rotates <paramref name="v"/> by the rotation taking <paramref name="from"/> onto
    /// <paramref name="to"/>, so its magnitude and its angle off the axis both survive.
    /// </summary>
    // rodrigues by hand rather than quaternion.fromtorotation: that member is native-backed and
    // throws securityexception outside a unity player (measured, not inferred), which would take
    // the whole redirect out of the test harness for the sake of one call
    public static Vector3 Redirect(Vector3 from, Vector3 to, Vector3 v)
    {
        // fails closed on non-finite input for the same reason aimchannels does: nan survives
        // every operation below, and a nan velocity would spawn a projectile that never retires
        if (!IsFinite(from) || !IsFinite(to) || !IsFinite(v))
            return v;
        var f = from.normalized;
        var t = to.normalized;
        var axis = Vector3.Cross(f, t);
        var s = axis.magnitude;
        // parallel, antiparallel, or a zero-length input (unity's managed normalized returns zero
        // for one): there is no unique rotation axis. the runtime cap clamp makes the antiparallel
        // case unreachable, but failing closed here does not depend on that holding
        if (s < 1e-6f)
            return v;
        var c = Vector3.Dot(f, t);
        var n = axis / s;
        return v * c + Vector3.Cross(n, v) * s + n * (Vector3.Dot(n, v) * (1f - c));
    }

    /// <summary>The angle a shot would be bent through, in degrees.</summary>
    // a degenerate direction reads as zero here, which puts it inside every cap - and redirect
    // then returns the velocity unchanged, so the pair still resolves to "uncorrected"
    public static float RedirectDegrees(Vector3 from, Vector3 to) => AimMath.AngleBetween(from, to);

    /// <summary>The configured cap, forced into a finite value the redirect can rely on.</summary>
    // the slider's range is ui-only: setting<t>.bind passes no acceptablevaluerange, so a
    // hand-edited cfg holds 180 or nan just as easily as 45, and an unclamped cap silently turns
    // a shot this design calls impossible into an uncorrected one
    public static float ClampMaxRedirect(float degrees)
    {
        // mathf.clamp compares with < and >, both false against nan, so nan passes straight
        // through it and needs its own branch
        if (float.IsNaN(degrees))
            return MinRedirectDegrees;
        return Mathf.Clamp(degrees, MinRedirectDegrees, MaxRedirectDegrees);
    }

    /// <summary>
    /// Whether a press-to-fire request becomes a shot, and if not, why not.
    /// </summary>
    // extracted as a pure function because everything it decides is otherwise unreachable from
    // the harness: the double-fire collapse, each refusal, and the cap boundary. the overlay
    // reads the same result, so the report and the shot cannot drift
    public static SilentShotOutcome DecideShot(in SilentShotInputs inputs)
    {
        if (!inputs.HasWeapon)
            return SilentShotOutcome.RefusedNoWeapon;
        if (!inputs.HasLock)
            return SilentShotOutcome.RefusedNoLock;
        if (!inputs.HasSolution)
            return SilentShotOutcome.RefusedNoSolution;
        // written as !(<=) rather than (>) so a nan angle refuses instead of passing
        if (!(inputs.RedirectDegrees <= ClampMaxRedirect(inputs.MaxRedirectDegrees)))
            return SilentShotOutcome.RefusedOverCap;
        if (inputs.WeaponBusy)
            return SilentShotOutcome.RefusedWeaponBusy;
        if (inputs.AlreadyFiredThisFrame)
            return SilentShotOutcome.RefusedAlreadyFired;
        // gunclippingray dereferences attachments.firepoint and holder.camobject unconditionally,
        // so a missing component is a refusal rather than a crash
        if (!inputs.ComponentsPresent)
            return SilentShotOutcome.RefusedMissingComponent;
        // a clipping shot resolves instantly along firepoint.forward and then discards the
        // projectile, so there would be nothing left to redirect
        if (inputs.BarrelClipping)
            return SilentShotOutcome.RefusedClipping;
        return SilentShotOutcome.Corrected;
    }

    /// <summary>
    /// Whether an outcome should overwrite the overlay's single last-shot slot, given whether
    /// this frame is the one the key went down on.
    /// </summary>
    // the overlay has one slot and a held key produces one attempt per frame. weaponbusy and
    // alreadyfired are a hold's expected steady state rather than information - between two shots
    // of a 0.1 s weapon at 100 fps, nine frames refuse busy and one corrects - so they report on
    // the edge only and the previous result stands. a lone press is its own edge frame, so
    // single-press behaviour is unchanged
    public static bool ShouldRecord(SilentShotOutcome outcome, bool isInitialPress)
    {
        switch (outcome)
        {
            case SilentShotOutcome.RefusedWeaponBusy:
            case SilentShotOutcome.RefusedAlreadyFired:
                return isInitialPress;
            // refusednolock and refusedovercap overwrite freely on purpose: losing the lock or
            // walking past the cap is exactly why the burst stopped
            default:
                return true;
        }
    }

    private static bool IsFinite(Vector3 v) => IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
