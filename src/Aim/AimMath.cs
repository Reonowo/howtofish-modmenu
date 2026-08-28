using UnityEngine;

namespace HowToFish.ModMenu.Aim;

// quaternion.euler / lookrotation / eulerangles are ecalls and throw outside a unity player, so
// the one conversion the aim math needs most has to be ours. unity's convention: euler x is pitch
// with positive pointing down, euler y is yaw measured from +z toward +x
public static class AimMath
{
    public static void DirectionToEuler(Vector3 direction, out float pitch, out float yaw)
    {
        var unit = direction.normalized;
        pitch = -Mathf.Asin(Mathf.Clamp(unit.y, -1f, 1f)) * Mathf.Rad2Deg;
        yaw = Mathf.Atan2(unit.x, unit.z) * Mathf.Rad2Deg;
    }

    public static Vector3 EulerToDirection(float pitch, float yaw)
    {
        var elevation = -pitch * Mathf.Deg2Rad;
        var heading = yaw * Mathf.Deg2Rad;
        var horizontal = Mathf.Cos(elevation);
        return new Vector3(horizontal * Mathf.Sin(heading), Mathf.Sin(elevation), horizontal * Mathf.Cos(heading));
    }

    public static float AngleBetween(Vector3 a, Vector3 b)
    {
        var denominator = a.magnitude * b.magnitude;
        if (denominator < 1e-9f)
            return 0f;  // a degenerate vector has no angle; callers treat that as aligned
        return Mathf.Acos(Mathf.Clamp(Vector3.Dot(a, b) / denominator, -1f, 1f)) * Mathf.Rad2Deg;
    }
}
