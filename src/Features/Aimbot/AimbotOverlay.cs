using HowToFish.ModMenu.Aim;
using HowToFish.ModMenu.Core.Services;
using HowToFish.ModMenu.UI;
using UnityEngine;

namespace HowToFish.ModMenu.Features.Aimbot;

// engine-neutral by construction: the feature reads the game, this only draws numbers
internal struct AimbotDebugSnapshot
{
    public bool Engaged;
    public bool HasLock;
    public string TargetName;
    public TargetPool Pool;
    public Vector3 AimPoint;
    public Vector3 InterceptPoint;
    public Vector3 Velocity;        // the world velocity the solve was given
    public Vector3 BoatVelocity;    // its boat half; zero for creatures and off-boat players
    public float Distance;
    public bool HasSolution;
    public float FlightTime;
    public bool GateOpen;
    public float GateErrorDegrees;
    public float GateThresholdDegrees;
    public Vector3 MuzzleOrigin;
    public Vector3 MuzzleForward;
    public Vector3 CameraForward;
    public float WaterPlane;        // WaterHeight - 0.5, the retirement height
    public float WaterFloor;        // plus WaterMargin
    public float TargetClearance;   // aim point above the retirement height
    public float LookInputMagnitude;
    public bool BarrelClipping;
    public bool PendingShot;
    public SilentAimMode SilentMode;
    public bool SilentArmed;        // silent aim applies to the held weapon right now
    public bool Steering;           // this mod may write to the camera
    public float RedirectDegrees;   // live muzzle-to-solution angle
    public float RedirectCapDegrees;
    public bool DecoyEnabled;
    public SilentShotOutcome LastShotOutcome;
    public float LastShotRedirectDegrees;
    public RejectReason BestRejectReason;
    public Vector3 BestRejectPoint;
}

internal static class AimbotOverlay
{
    // roles, not hexes, so an accent swap or a palette change reaches the overlay too.
    // camera and reject take DIFFERENT roles deliberately: they can be drawn in the same frame
    // (below) and today read as clearly different neutrals, so sharing one role would leave alpha
    // as their only separation. camera keeps its 0.6 alpha because the line's job is to read as
    // the faint reference against the muzzle line
    private static Color LockColor => Theme.Error;
    private static Color InterceptColor => Theme.Warning;
    private static Color VelocityColor => Theme.Info;
    private static Color BoatColor => Theme.Debug;
    private static Color MuzzleColor => Theme.Success;
    private static Color CameraColor => new Color(Theme.TextDim.r, Theme.TextDim.g, Theme.TextDim.b, 0.6f);
    private static Color RejectColor => Theme.TextDisabled;
    private static Color TextColor => Theme.TextBody;

    internal static void Draw(in AimbotDebugSnapshot snapshot)
    {
        DrawWorld(snapshot);
        global::HowToFish.ModMenu.UI.Draw.Label(TextAnchorPoint(), BuildText(snapshot), TextColor);
    }

    private static void DrawWorld(in AimbotDebugSnapshot snapshot)
    {
        if (snapshot.BestRejectReason != RejectReason.None
            && GameContext.WorldToScreen(snapshot.BestRejectPoint, out var rejected))
            global::HowToFish.ModMenu.UI.Draw.Box(new Rect(rejected.x - 6f, rejected.y - 6f, 12f, 12f), RejectColor);

        // muzzle forward against camera forward makes rig divergence visible: the solve is from
        // the muzzle, the steer is of the camera, and the gap between these two is the parallax
        if (GameContext.WorldToScreen(snapshot.MuzzleOrigin, out var muzzle))
        {
            if (GameContext.WorldToScreen(snapshot.MuzzleOrigin + snapshot.MuzzleForward * 3f, out var along))
                global::HowToFish.ModMenu.UI.Draw.Line(muzzle, along, MuzzleColor);
            if (GameContext.WorldToScreen(snapshot.MuzzleOrigin + snapshot.CameraForward * 3f, out var eye))
                global::HowToFish.ModMenu.UI.Draw.Line(muzzle, eye, CameraColor);
        }

        if (!snapshot.HasLock || !GameContext.WorldToScreen(snapshot.AimPoint, out var aim))
            return;

        var half = Mathf.Clamp(220f / Mathf.Max(snapshot.Distance, 1f), 8f, 90f);
        global::HowToFish.ModMenu.UI.Draw.Box(new Rect(aim.x - half, aim.y - half, half * 2f, half * 2f), LockColor);

        // lead and drop are visible as the gap between these two points
        if (snapshot.HasSolution && GameContext.WorldToScreen(snapshot.InterceptPoint, out var intercept))
            global::HowToFish.ModMenu.UI.Draw.Line(aim, intercept, InterceptColor);

        // the velocity split is the thing most worth eyeballing on a boat: those two summing
        // correctly is what the whole boat correction rests on
        if (GameContext.WorldToScreen(snapshot.AimPoint + snapshot.Velocity, out var velocityTip))
            global::HowToFish.ModMenu.UI.Draw.Line(aim, velocityTip, VelocityColor);
        if (snapshot.BoatVelocity.sqrMagnitude > 1e-6f
            && GameContext.WorldToScreen(snapshot.AimPoint + snapshot.BoatVelocity, out var boatTip))
            global::HowToFish.ModMenu.UI.Draw.Line(aim, boatTip, BoatColor);
    }

    private static string BuildText(in AimbotDebugSnapshot snapshot)
    {
        if (!snapshot.Engaged)
            // a press-to-fire refusal disengages on the very next frame, so the reason has to
            // survive into the unengaged line or it is never actually readable
            return snapshot.LastShotOutcome == SilentShotOutcome.None
                ? "aimbot: not engaged"
                : $"aimbot: not engaged\nlast shot: {snapshot.LastShotOutcome} at {snapshot.LastShotRedirectDegrees:0.00} deg";

        var lockLine = snapshot.HasLock
            ? $"lock: {snapshot.TargetName} [{snapshot.Pool}] {snapshot.Distance:0.0} m"
            : $"lock: none   best reject: {snapshot.BestRejectReason}";
        var flight = snapshot.HasSolution ? $"{snapshot.FlightTime:0.000} s" : "no solution";
        var gate = snapshot.GateOpen ? "OPEN" : "shut";

        return string.Join("\n", new[]
        {
            lockLine,
            $"flight: {flight}   gate: {gate} {snapshot.GateErrorDegrees:0.00} / {snapshot.GateThresholdDegrees:0.00} deg",
            $"water: plane {snapshot.WaterPlane:0.00}  floor {snapshot.WaterFloor:0.00}  clearance {snapshot.TargetClearance:0.00}",
            $"vel: {snapshot.Velocity.magnitude:0.00} m/s  (boat {snapshot.BoatVelocity.magnitude:0.00} m/s)",
            $"look: {snapshot.LookInputMagnitude:0.000}   barrel clipping: {(snapshot.BarrelClipping ? "yes" : "no")}   pending shot: {(snapshot.PendingShot ? "yes" : "no")}",
            $"silent: {snapshot.SilentMode}{(snapshot.SilentArmed ? " ARMED" : string.Empty)}   steering: {(snapshot.Steering ? "yes" : "no")}   redirect: {snapshot.RedirectDegrees:0.00} / {snapshot.RedirectCapDegrees:0.00} deg   decoy: {(snapshot.DecoyEnabled ? "on" : "off")}",
            $"last shot: {snapshot.LastShotOutcome} at {snapshot.LastShotRedirectDegrees:0.00} deg",
        });
    }

    private static Vector2 TextAnchorPoint() => new Vector2(Screen.width * 0.5f, Screen.height - 110f);
}
