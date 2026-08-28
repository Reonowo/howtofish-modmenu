using UnityEngine;

namespace HowToFish.ModMenu.Aim;

public enum AimStyle
{
    Assist,
    Snap,
}

// pure functions of (error, dt, params) -> delta, in degrees, with error.x = pitch and
// error.y = yaw to match playercamera._rot. stage b replaces this file and nothing else:
// same signature, same call site
public static class AimChannels
{
    public static Vector2 Step(AimStyle style, Vector2 error, float deltaTime,
        float trackingSharpness, float maxTurnSpeed, float manualLook)
        => style == AimStyle.Snap
            ? Snap(error)
            : Assist(error, deltaTime, trackingSharpness, maxTurnSpeed, manualLook);

    public static Vector2 Snap(Vector2 error)
        => IsFinite(error.x) && IsFinite(error.y) ? error : Vector2.zero;

    public static Vector2 Assist(Vector2 error, float deltaTime, float trackingSharpness,
        float maxTurnSpeed, float manualLook)
    {
        // fails closed on non-finite input rather than propagating it. the sliders declare a min
        // and a max, but the framework binds a cfg value verbatim - no acceptablevaluerange - so a
        // hand-edited nan reaches here, and nan survives every operation below: exp(nan) is nan,
        // clamp01(nan) is nan, and clampmagnitude leaves it alone because `nan > max` is false.
        // a nan delta reaching playercamera._rot is unrecoverable, since every later deltaangle
        // taken off a nan _rot is nan too and disabling the feature cannot undo it
        if (!IsFinite(error.x) || !IsFinite(error.y) || !IsFinite(deltaTime)
            || !IsFinite(trackingSharpness) || !IsFinite(maxTurnSpeed) || !IsFinite(manualLook))
            return Vector2.zero;
        // 1 - exp(-k dt) rather than a per-frame lerp: frame-rate independent by construction,
        // and the same form the shipped assist uses
        var gain = (1f - Mathf.Exp(-trackingSharpness * deltaTime)) * (1f - Mathf.Clamp01(manualLook));
        return Vector2.ClampMagnitude(error * gain, maxTurnSpeed * deltaTime);
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
