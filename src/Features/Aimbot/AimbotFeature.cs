using System.Collections.Generic;
using HarmonyLib;
using HowToFish.ModMenu.Aim;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Services;
using HowToFish.ModMenu.Core.Settings;
using HowToFish.ModMenu.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HowToFish.ModMenu.Features.Aimbot;

public enum ActivationMode
{
    HoldKey,
    Always,
    WhileAds,
}

public enum SilentAimMode
{
    Off,
    HoldKey,
    Always,
    WhileAds,
}

public sealed class AimbotFeature : Feature<AimbotFeature>
{
    public override string Name => "Aimbot";
    public override Tab Tab => Tab.Aimbot;
    public override string Description => "leads and drops onto players and creatures, and holds fire until the muzzle has settled";
    public override MenuIcon Icon => MenuIcon.Crosshair;

    // a weapon prefab can legitimately ship with zero _spread (a perfectly accurate weapon), and
    // gatefraction * 0 is an exact zero threshold that two independently solved float vectors will
    // never land inside of - which would leave holdfireuntilsettled unable to ever open the gate
    // for that weapon. the floor keeps the gate always eventually openable
    private const float MinGateSpreadDegrees = 0.5f;

    // declaration order is menu order: engagement rules up front, the rest behind Advanced
    private readonly Setting<ActivationMode> _activation;
    private readonly Setting<Bind> _aimKey;
    private readonly Setting<bool> _targetPlayers;
    private readonly Setting<bool> _targetCreatures;
    private readonly Setting<AimStyle> _aimStyle;
    private readonly Setting<TargetPriority> _targetPriority;
    private readonly Setting<float> _acquireCone;
    private readonly Setting<float> _breakAngle;
    private readonly Setting<float> _maxDistance;
    private readonly Setting<bool> _requireVisible;
    private readonly Setting<float> _aimHeightOffset;
    private readonly Setting<bool> _holdFireUntilSettled;
    private readonly Setting<SilentAimMode> _silentAim;
    private readonly Setting<Bind> _silentKey;
    private readonly Setting<Bind> _silentShotKey;
    private readonly Setting<bool> _showDebug;

    private readonly Setting<float> _maxTurnSpeed;
    private readonly Setting<float> _trackingSharpness;
    private readonly Setting<bool> _manualOverride;
    private readonly Setting<float> _manualOverrideScale;
    private readonly Setting<bool> _leadTargets;
    private readonly Setting<bool> _gravityCompensation;
    private readonly Setting<float> _estimatorResponsiveness;
    private readonly Setting<float> _predictionTrust;
    private readonly Setting<float> _maxRangeFraction;
    private readonly Setting<float> _waterMargin;
    private readonly Setting<float> _gateFraction;
    private readonly Setting<float> _pendingShotWindow;
    private readonly Setting<float> _scanInterval;
    private readonly Setting<float> _silentMaxRedirect;
    private readonly Setting<bool> _silentDecoyShots;
    private readonly Setting<bool> _silentFreesCamera;

    public AimbotFeature()
    {
        _activation = Choice("Activation", ActivationMode.HoldKey, "when the aimbot is engaged at all");
        _aimKey = HotkeySetting("AimKey", Bind.FromKey(Key.LeftAlt), "hold this while Activation is HoldKey");
        _targetPlayers = Toggle("TargetPlayers", true, "consider remote players");
        _targetCreatures = Toggle("TargetCreatures", true, "consider creatures");
        _aimStyle = Choice("AimStyle", AimStyle.Assist, "Assist eases toward the solution, Snap jumps to it");
        _targetPriority = Choice("TargetPriority", TargetPriority.Crosshair, "how candidates are ranked");
        _acquireCone = Slider("AcquireCone", 18f, 1f, 90f, "half-angle in which a new target can be acquired");
        _breakAngle = Slider("BreakAngle", 40f, 1f, 180f, "angle at which a held lock is dropped");
        _maxDistance = Slider("MaxDistance", 60f, 5f, 200f, "furthest target considered, in metres");
        _requireVisible = Toggle("RequireVisible", true, "skip targets behind level or boat geometry");
        _aimHeightOffset = Slider("AimHeightOffset", 0f,
            PlayerHitbox.CrouchedBottomOffset, PlayerHitbox.TopOffset,
            "aim point relative to a player's chest; 0 is the centre of the hitbox");
        _holdFireUntilSettled = Toggle("HoldFireUntilSettled", true, "block shots until the muzzle is on the solution");
        _silentAim = Choice("SilentAim", SilentAimMode.Off, "when shots are corrected without moving the view");
        _silentKey = HotkeySetting("SilentKey", Bind.FromKey(Key.V), "hold this while SilentAim is HoldKey");
        _silentShotKey = HotkeySetting("SilentShotKey", Bind.None, "hold to fire corrected shots at the weapon's fire rate");
        _showDebug = Toggle("ShowDebug", false, "draw the solver's working in the world");

        Section("Advanced");

        _maxTurnSpeed = Slider("MaxTurnSpeed", 1000f, 30f, 3000f, "degrees per second the camera may be turned");
        _trackingSharpness = Slider("TrackingSharpness", 10f, 0.5f, 40f, "assist gain rate; 10 is about a 100 ms time constant");
        _manualOverride = Toggle("ManualOverride", true, "back off while you are moving the mouse yourself");
        _manualOverrideScale = Slider("ManualOverrideScale", 1f, 0.01f, 20f, "look-input units per full suppression; calibrate from the overlay");
        _leadTargets = Toggle("LeadTargets", true, "aim where the target will be, not where it is");
        _gravityCompensation = Toggle("GravityCompensation", true, "compensate for projectile drop");
        _estimatorResponsiveness = Slider("EstimatorResponsiveness", 0.1f, 0.01f, 1f, "creature velocity smoothing time constant in seconds; smaller is snappier");
        _predictionTrust = Slider("PredictionTrust", 0.4f, 0.05f, 5f, "how many seconds ahead the target's current velocity is trusted");
        _maxRangeFraction = Slider("MaxRangeFraction", 0.9f, 0.1f, 1f, "fraction of the projectile's range the intercept must sit inside");
        _waterMargin = Slider("WaterMargin", 0.25f, 0f, 3f, "clearance required above the projectile's water retirement plane");
        _gateFraction = Slider("GateFraction", 0.5f, 0.05f, 2f, "trigger opens within this fraction of the weapon's spread");
        _pendingShotWindow = Slider("PendingShotWindow", 0.5f, 0f, 2f, "how long a blocked shot is remembered; 0 drops it");
        _scanInterval = Slider("ScanInterval", 0.1f, 0.02f, 1f, "seconds between target scans while unlocked");
        _silentMaxRedirect = Slider("SilentMaxRedirect", 45f, 1f, 90f, "largest angle a shot may be bent; wider is more obvious");
        _silentDecoyShots = Toggle("SilentDecoyShots", false, "send other players the uncorrected shot; the damage still reports the corrected impact point, so the two disagree");
        _silentFreesCamera = Toggle("SilentFreesCamera", true, "stop steering the view while silent aim is armed");
    }

    private struct CandidateHandle
    {
        public PlayerInfo Player;
        public CreatureInfo Creature;
    }

    // rebuilt in place every scan so the per-frame path allocates nothing
    private readonly List<AimCandidate> _candidates = new List<AimCandidate>();
    private readonly List<CandidateHandle> _handles = new List<CandidateHandle>();

    // _engaged means the pipeline runs; _steer means the camera receives a delta. stage a had one
    // flag doing both, which is exactly what silent aim has to separate
    private bool _engaged;
    private bool _steer;
    // the key is read once per frame and latched, because it acts at four points: as an engagement
    // source, as an arming source, as a shot request, and as a scan trigger. independent polls
    // would be independent chances to disagree with each other. the first three want the LEVEL -
    // that is what makes a held key repeat - and only the fourth wants the edge
    private bool _silentShotRequested;
    // the edge of the same key, with exactly two readers: the scan-interval override below, which
    // level-triggered would force a full buildcandidates scan every frame the key is held with
    // nothing locked, and shouldrecord, which keeps a hold's steady-state refusals out of the
    // last-shot report. never an engagement, arming or shot source
    private bool _silentShotPressed;
    // recorded rather than inferred from cooldown: no cooldown prefixes weapon.hascooldown() and
    // forces it false, so with that feature on, "the weapon is on cooldown now, therefore it
    // already fired" is wrong and one press would yield two shots and two ammo decrements
    private bool _shotFiredThisFrame;
    private Vector2 _pendingAimDelta;

    // the lock; at most one of these is non-null. global:: because the sibling namespace
    // HowToFish.ModMenu.Features.Player (ZoomFeature's) shadows the game's global Player type here
    private global::Player _lockedPlayer;
    private Creature _lockedCreature;
    private VelocitySmoother _lockedVelocity;
    private PlayerInfo _lockedPlayerInfo;
    private CreatureInfo _lockedCreatureInfo;
    private Vector3 _lockedAimPoint;

    private float _nextScanTime;
    private object _suppressedTarget;
    private float _suppressUntil;

    private Weapon _weapon;
    private Vector3 _origin;
    private Vector3 _forward;
    private InterceptSolution _solution;

    private RejectReason _bestRejectReason;
    private float _bestRejectCost;
    private Vector3 _bestRejectPoint;

    // the latch stores which weapon the intent was recorded against: playerholding.sethelditem can
    // swap the held item inside the window, and an unqualified intent would discharge through
    // whatever is now in hand
    private Weapon _pendingWeapon;
    private float _pendingExpiry;

    // the redirect latch. non-null means weapon.shoot() is between its own prefix and its
    // finalizer for the weapon in our hands, and the projectilemanager prefixes may rewrite
    // velocities. it is weapon-bound, not call-bound: weaponinfo.weapon identifies which gun,
    // never which addprojectile invocation
    private Weapon _redirectWeapon;
    private Vector3 _redirectFrom;
    private Vector3 _redirectTo;

    // the originals, saved for the wire. two flags rather than one, because server.addprojectile
    // and server.addprojectiles are different methods and each prefix must only fire for the call
    // its own sibling saved for
    private bool _decoySingleArmed;
    private Vector3 _decoySingle;
    private bool _decoyManyArmed;
    private Vector3[] _decoyMany;

    private SilentShotOutcome _lastShotOutcome;
    private float _lastShotRedirectDegrees;

    private AimbotDebugSnapshot _debug;

    internal bool HasLock => _lockedPlayer != null || _lockedCreature != null;

    // the smoother takes a rate; the setting is the time constant, so the menu reads the way a
    // human thinks about smoothing while the maths keeps the 1 - exp(-k dt) form
    private float VelocityRate => 1f / Mathf.Max(_estimatorResponsiveness.Value, 0.01f);

    // clamped where it is read, not only by the slider: setting<t>.bind passes no
    // acceptablevaluerange, so a hand-edited cfg reaches here holding anything
    private float ClampedMaxRedirect => SilentAim.ClampMaxRedirect(_silentMaxRedirect.Value);

    public override void OnDisabled()
    {
        // cleared here too, not just dropped: on the frame after re-enabling, if
        // playercamera.update beats modmenuhost.update, the camera prefix would otherwise read a
        // stale _engaged == true and suppress the shipped aim assist for one frame
        _engaged = false;
        _steer = false;
        _silentShotRequested = false;
        _silentShotPressed = false;
        _shotFiredThisFrame = false;
        // the overlay's last-shot line would otherwise survive a disable and re-enable, showing a
        // result from before the feature was switched off with nothing to mark it stale
        _lastShotOutcome = SilentShotOutcome.None;
        _lastShotRedirectDegrees = 0f;
        DropLock();
    }

    public override void OnWorldGUI()
    {
        if (!_showDebug.Value)
            return;
        // the last-shot report outlives engagement on purpose. a tap with sustained silent mode
        // off engages the pipeline for exactly one frame, so a report that died with _engaged
        // would be readable for about ten milliseconds. seeding it here rather than in
        // capturedebug also covers the refusals recorded on the early-return paths, which never
        // reach capturedebug at all
        _debug.LastShotOutcome = _lastShotOutcome;
        _debug.LastShotRedirectDegrees = _lastShotRedirectDegrees;
        AimbotOverlay.Draw(_debug);
    }

    public override void OnUpdate()
    {
        _pendingAimDelta = Vector2.zero;
        _engaged = false;
        _steer = false;
        _silentShotRequested = false;
        _silentShotPressed = false;
        _shotFiredThisFrame = false;
        _debug = default;

        if (!GameContext.IsInGame || MenuRenderer.IsOpen)
        {
            // the menu blocks its own window's camera look (inputblocker unlocks the mouse, which
            // zeroes playercamera.lookinput) but featuremanager.tick keeps running underneath it -
            // so with activation=always and aimstyle=snap the camera would otherwise snap under the
            // open window with no manual-override signal available to suppress it
            DropLock();
            return;
        }
        // read before the engagement gate, because the key is an engagement source in its own
        // right: it must be able to engage a pipeline that neither activation nor hold-arm would.
        // suppressthisframe only actually covers the edge poll below: it is active||capturedthisframe,
        // and capturedthisframe is cleared at the top of the next tick, so it is true for exactly
        // the capture frame. waspressed consumes its edge on that one frame and never recurs, so
        // the guard is sufficient for it - but ispressed stays true for every later frame the key
        // is physically down, which the guard does nothing about. what actually covers the level
        // poll is the menurenderer.isopen check above: rebinding is reachable only through
        // widgets.hotkeybutton, which draws only while the menu window is open, so this method has
        // already returned on every frame suppressthisframe could be true. the one gap is the
        // frame the menu is closed - modmenuhost.update runs menurenderer.checktoggle before
        // featuremanager.tick, so isopen is already false here while the key may still be held
        // from the closing press. that window is accepted rather than closed here; the smoke
        // checklist has the row that exercises it
        // both read false while the key is unbound: keypoll falls through mouse == none to
        // ispressed(key.none), which returns false at its own guard
        var silentKeyLive = !HotkeyCapture.SuppressThisFrame;
        _silentShotRequested = silentKeyLive && KeyPoll.IsPressed(_silentShotKey.Value);
        _silentShotPressed = silentKeyLive && KeyPoll.WasPressed(_silentShotKey.Value);

        var player = GameContext.LocalPlayer;
        var camera = player.Camera;
        _weapon = HeldWeaponNow();
        var mainActivation = camera != null && _weapon != null && EvaluateActivation(_weapon);
        var silentArmed = camera != null && _weapon != null && EvaluateSilentArmed(_weapon);
        if (camera == null || _weapon == null || !(mainActivation || silentArmed || _silentShotRequested))
        {
            // a press with nothing held still earns its refusal. this gate is the only thing
            // between it and decideshot, whose first branch - and the HasWeapon input feeding it -
            // exist precisely for this case and are otherwise unreachable outside the harness
            if (_silentShotRequested && _weapon == null)
                RecordShotOutcome(SilentShotOutcome.RefusedNoWeapon, 0f);
            // activation is a lock precondition, not just a steering gate: a lock that outlived
            // its activation would keep the trigger gate armed on something we are no longer aiming
            DropLock();
            return;
        }
        _engaged = true;
        // the camera half. silentfreescamera covers the SUSTAINED armed case only, because that
        // mode is about the camera - the shot key is not. suspending steering because someone is
        // firing silently would fight the very correction the shot depends on
        _steer = mainActivation && !(silentArmed && _silentFreesCamera.Value);

        ResolveMuzzle(camera);
        var speed = _weapon._projSpeed;
        var weaponInfo = _weapon._weaponInfo;
        var gravity = _gravityCompensation.Value && weaponInfo != null ? weaponInfo.ProjectileGravity : 0f;
        var manager = ProjectileManager.Instance;
        var maxRange = manager != null ? manager._maxProjectileRange : 0f;
        if (speed <= 0f || maxRange <= 0f)
        {
            DropLock();
            return;
        }

        // a heuristic search bound, not a physical lifetime, and set generously on purpose:
        // overshooting costs only march steps, undershooting silently deletes long solutions
        var ceiling = 2f * maxRange / speed;
        var waterFloor = WaterRetirementPlane() + _waterMargin.Value;
        var context = BuildContext(camera, waterFloor, maxRange);

        MaintainLock(context, speed, gravity, ceiling, maxRange, waterFloor);
        if (!HasLock)
        {
            // a press must not be swallowed by the scan interval, so it can acquire from cold
            // rather than waiting up to scaninterval seconds for its own shot. the EDGE, not the
            // level: zeroing the clock every frame the key is held with nothing locked would force
            // a full buildcandidates scan per frame, which is the one real performance regression
            // this change had available and the only reason the flag split exists at all
            if (_silentShotPressed)
                _nextScanTime = 0f;
            TryAcquire(context, speed, gravity, ceiling, maxRange, waterFloor);
        }
        // a silent-only frame computes no delta rather than computing one nothing applies
        if (HasLock && _solution.HasSolution && _steer)
            Steer(camera);
        _shotFiredThisFrame = ReleasePendingShot();
        TrySilentShot();

        if (_showDebug.Value)
            CaptureDebug(camera, waterFloor);
    }

    // gathered in onupdate rather than in onworldgui: the clipping ray is a real raycast, and the
    // world pass runs on every repaint event
    private void CaptureDebug(PlayerCamera camera, float waterFloor)
    {
        var gateOpen = GateOpen(_weapon, out var gateError, out var gateThreshold);
        var plane = WaterRetirementPlane();
        var aimPoint = _lockedAimPoint;

        var velocity = Vector3.zero;
        var boatVelocity = Vector3.zero;
        var name = "none";
        var distance = 0f;
        if (_lockedPlayerInfo != null)
        {
            velocity = PlayerCache.WorldVelocityAt(_lockedPlayerInfo, aimPoint);
            boatVelocity = PlayerCache.BoatVelocityAt(_lockedPlayerInfo, aimPoint);
            name = _lockedPlayerInfo.Name;
            distance = _lockedPlayerInfo.Distance;
        }
        else if (_lockedCreatureInfo != null)
        {
            velocity = _lockedVelocity.Value;
            name = _lockedCreatureInfo.Creature != null ? _lockedCreatureInfo.Creature.name : "creature";
            distance = _lockedCreatureInfo.Distance;
        }

        // gunclippingray dereferences attachments.firepoint AND holder.camobject unconditionally;
        // guarded the same way resolvemuzzle guards its own attachments access, because showdebug
        // is left on for a whole smoke session and a null here would fault the feature out after
        // three throwing frames rather than just report "not clipping"
        var barrelClipping = CanTestClipping(_weapon) && _weapon.GunClippingRay().transform != null;

        // the instrument for tuning silentmaxredirect: spec open item 2 says 45 degrees is
        // reasoned rather than measured, and this is the number to measure it against - especially
        // at point-blank, on a fast crosser, and on a high-drop projectile at range
        var redirectDegrees = _solution.HasSolution
            ? SilentAim.RedirectDegrees(MuzzleForward(_weapon), _solution.LaunchDirection)
            : 0f;

        _debug = new AimbotDebugSnapshot
        {
            Engaged = true,
            HasLock = HasLock,
            TargetName = name,
            Pool = _lockedPlayerInfo != null ? TargetPool.Player : TargetPool.Creature,
            AimPoint = aimPoint,
            InterceptPoint = _solution.InterceptPoint,
            Velocity = velocity,
            BoatVelocity = boatVelocity,
            Distance = distance,
            HasSolution = _solution.HasSolution,
            FlightTime = _solution.FlightTime,
            GateOpen = gateOpen,
            GateErrorDegrees = gateError,
            GateThresholdDegrees = gateThreshold,
            MuzzleOrigin = _origin,
            MuzzleForward = _forward,
            CameraForward = camera.CamTransform.forward,
            WaterPlane = plane,
            WaterFloor = waterFloor,
            TargetClearance = HasLock ? aimPoint.y - plane : 0f,
            LookInputMagnitude = camera.LookInput.magnitude,
            // distinguishes "the aimbot missed" from "the barrel was in a wall": on a clipping hit
            // weapon.shoot resolves the shot immediately and hitscan-style along firepoint.forward
            // and throws the projectile away, so lead and drop are irrelevant on that path
            BarrelClipping = barrelClipping,
            PendingShot = _pendingWeapon != null,
            SilentMode = _silentAim.Value,
            SilentArmed = SilentActiveFor(_weapon),
            Steering = _steer,
            RedirectDegrees = redirectDegrees,
            RedirectCapDegrees = ClampedMaxRedirect,
            DecoyEnabled = _silentDecoyShots.Value,
            LastShotOutcome = _lastShotOutcome,
            LastShotRedirectDegrees = _lastShotRedirectDegrees,
            BestRejectReason = _bestRejectReason,
            BestRejectPoint = _bestRejectPoint,
        };
    }

    // origin and forward come from the camera, matching the shipped assist's own frame of
    // reference. the muzzle is used for the solve and the gate, never for scoring
    private ScoringContext BuildContext(PlayerCamera camera, float waterFloor, float maxRange)
    {
        var rot = camera._rot;
        return new ScoringContext(camera.CamTransform.position,
            AimMath.EulerToDirection(rot.x, rot.y),
            _acquireCone.Value, EffectiveMaxDistance(maxRange), waterFloor, _targetPriority.Value);
    }

    // the range pre-filter is cheap and kept only to stop hopeless candidates reaching the solver;
    // the authoritative test is the post-solve one on the intercept point, which is what correctly
    // rejects a target still inside the radius but running out of it during the flight
    private float EffectiveMaxDistance(float maxRange)
        => Mathf.Min(_maxDistance.Value, _maxRangeFraction.Value * maxRange);

    private void MaintainLock(in ScoringContext context, float speed, float gravity, float ceiling,
        float maxRange, float waterFloor)
    {
        if (!HasLock)
            return;
        if (!TryBuildLockedCandidate(out var candidate))
        {
            DropLock();
            return;
        }

        // every hard filter re-breaks the lock each frame, not just breakangle: the shipped
        // cantracktarget rechecks distance and obstruction on every update too. without this a
        // target that boats out of range, dives under the water plane, or has its pool toggled off
        // stays locked and keeps the trigger gate armed on something we can no longer hit. only
        // the acquire-specific cone is relaxed, to breakangle
        var holding = new ScoringContext(context.Origin, context.Forward, _breakAngle.Value,
            context.MaxDistance, waterFloor, context.Priority);
        if (TargetScoring.Reject(candidate, holding) != RejectReason.None
            || (_requireVisible.Value && IsObstructed(context.Origin, candidate.AimPoint)))
        {
            DropLock();
            return;
        }

        _solution = SolveFor(candidate, speed, gravity, ceiling);
        if (Ballistics.IsReachable(_solution, _origin, maxRange, _maxRangeFraction.Value, waterFloor))
            return;

        // a locked target that cannot be solved or reached is suppressed for one scan interval, so
        // dropping it does not present as lock flapping at maximum range
        SuppressCurrentTarget();
        DropLock();
    }

    private void TryAcquire(in ScoringContext context, float speed, float gravity, float ceiling,
        float maxRange, float waterFloor)
    {
        if (Time.unscaledTime < _nextScanTime)
            return;
        _nextScanTime = Time.unscaledTime + _scanInterval.Value;

        BuildCandidates(context);

        // walked all the way down rather than solving only the top candidate: an unreachable best
        // (typically a creature heading for the water, whose current aim point clears the
        // pre-filter but whose intercept point dips below the retirement plane) would otherwise be
        // reselected and rejected identically on every scan, starving a lockable candidate ranked
        // just behind it. the walk must not stop at a fixed depth either: buildcandidates rebuilds
        // the list from scratch every scan, so a removal only lasts the scan that made it, and n
        // unreachable leaders under a depth-n cap starve everything behind them permanently.
        // termination comes from the list itself: every iteration either locks or removes one
        // candidate. the cost is O(n^2) in selectbest rescans plus up to n solves - two apiece
        // under leadtargets, since solvedamped solves twice - which is affordable only because n
        // is what survived the pre-filters (cone, range, los, water) and a scan is interval-gated
        while (_candidates.Count > 0)
        {
            var best = TargetScoring.SelectBest(_candidates, context);
            if (best < 0)
                return;

            var solution = SolveFor(_candidates[best], speed, gravity, ceiling);
            if (!Ballistics.IsReachable(solution, _origin, maxRange, _maxRangeFraction.Value, waterFloor))
            {
                // cost-compared exactly as consider does, because the walk visits candidates
                // best-first: overwriting unconditionally would leave the overlay reporting the
                // WORST reject of an exhausted scan, and would clobber a better-scoring
                // pre-filter reject with a worse solve-time one
                var rejectCost = TargetScoring.Cost(_candidates[best], context);
                if (rejectCost < _bestRejectCost)
                {
                    _bestRejectCost = rejectCost;
                    _bestRejectReason = solution.HasSolution ? RejectReason.Unreachable : RejectReason.NoSolution;
                    _bestRejectPoint = _candidates[best].AimPoint;
                }
                // _candidates and _handles are parallel lists, so the same index is dropped from
                // both, and the candidate is not retried within this scan
                _candidates.RemoveAt(best);
                _handles.RemoveAt(best);
                continue;
            }

            var handle = _handles[best];
            _lockedPlayerInfo = handle.Player;
            _lockedCreatureInfo = handle.Creature;
            _lockedPlayer = handle.Player != null ? handle.Player.Player : null;
            _lockedCreature = handle.Creature != null ? handle.Creature.Creature : null;
            _lockedAimPoint = _candidates[best].AimPoint;
            _lockedVelocity.Reset();
            _solution = solution;
            return;
        }
    }

    private void BuildCandidates(in ScoringContext context)
    {
        _candidates.Clear();
        _handles.Clear();
        _bestRejectReason = RejectReason.None;
        _bestRejectCost = float.MaxValue;

        // both pools are flattened into one list and scored in a single pass; scoring them
        // separately would let a nearby fish out-compete a player who is shooting at you
        if (_targetPlayers.Value)
        {
            foreach (var info in PlayerCache.Remote)
            {
                if (info.IsDead || info.Transform == null)
                    continue;
                var aimPoint = PlayerAimPoint(info);
                Consider(new AimCandidate(TargetPool.Player, aimPoint,
                        PlayerCache.WorldVelocityAt(info, aimPoint), info.HealthFraction),
                    new CandidateHandle { Player = info }, context);
            }
        }
        if (_targetCreatures.Value)
        {
            foreach (var info in CreatureCache.Live)
            {
                Consider(new AimCandidate(TargetPool.Creature, info.AimPoint, info.RawVelocity,
                        info.HealthFraction),
                    new CandidateHandle { Creature = info }, context);
            }
        }
    }

    // players have no per-bone hitbox registry in this game, so it is the body transform plus an
    // offset. the transform is the capsule centre, and the offset is clamped to the capsule rather
    // than to the slider, because the slider's range never reaches the stored value
    private Vector3 PlayerAimPoint(PlayerInfo info)
        => info.Transform.position + Vector3.up * PlayerHitbox.ClampHeightOffset(_aimHeightOffset.Value);

    private void Consider(in AimCandidate candidate, CandidateHandle handle, in ScoringContext context)
    {
        var reason = TargetScoring.Reject(candidate, context);
        if (reason == RejectReason.None && IsSuppressed(handle))
            reason = RejectReason.NoSolution;
        if (reason == RejectReason.None && _requireVisible.Value
            && IsObstructed(context.Origin, candidate.AimPoint))
            reason = RejectReason.NoLineOfSight;

        if (reason != RejectReason.None)
        {
            // the overlay reports the best-scoring rejected candidate, so a silent "no lock" reads
            // as a reason rather than as an unexplained silence
            var cost = TargetScoring.Cost(candidate, context);
            if (cost < _bestRejectCost)
            {
                _bestRejectCost = cost;
                _bestRejectReason = reason;
                _bestRejectPoint = candidate.AimPoint;
            }
            return;
        }
        _candidates.Add(candidate);
        _handles.Add(handle);
    }

    private bool TryBuildLockedCandidate(out AimCandidate candidate)
    {
        candidate = default;
        if (_lockedPlayer != null)
        {
            if (!_targetPlayers.Value)
                return false;
            var info = FindPlayer(_lockedPlayer);
            if (info == null || info.IsDead || info.Transform == null)
                return false;
            _lockedPlayerInfo = info;
            _lockedAimPoint = PlayerAimPoint(info);
            candidate = new AimCandidate(TargetPool.Player, _lockedAimPoint,
                PlayerCache.WorldVelocityAt(info, _lockedAimPoint), info.HealthFraction);
            return true;
        }
        if (_lockedCreature != null)
        {
            if (!_targetCreatures.Value)
                return false;
            var info = FindCreature(_lockedCreature);
            if (info == null)
                return false;
            _lockedCreatureInfo = info;
            _lockedAimPoint = info.AimPoint;
            // the smoother is per-lock, not per-creature: only the one candidate that actually gets
            // solved needs a velocity, and resetting on every lock change keeps it honest.
            // fakeworldvelocity only changes at fixedupdate cadence, which is why the smoother's
            // coefficient is frame-rate independent
            candidate = new AimCandidate(TargetPool.Creature, info.AimPoint,
                _lockedVelocity.Step(info.RawVelocity, Time.deltaTime, VelocityRate), info.HealthFraction);
            return true;
        }
        return false;
    }

    private InterceptSolution SolveFor(in AimCandidate candidate, float speed, float gravity, float ceiling)
    {
        // leadtargets off zeroes the velocity rather than the horizon weight, so the 1/2 g h
        // integrator bias survives; gravitycompensation off zeroes g, which removes both halves of
        // projectile gravity together. both exist so a miss can be bisected in one smoke session
        if (!_leadTargets.Value)
            return Ballistics.Solve(_origin, candidate.AimPoint, Vector3.zero, speed, gravity,
                Time.fixedDeltaTime, ceiling);
        return Ballistics.SolveDamped(_origin, candidate.AimPoint, candidate.Velocity, speed, gravity,
            Time.fixedDeltaTime, ceiling, _predictionTrust.Value);
    }

    private void Steer(PlayerCamera camera)
    {
        AimMath.DirectionToEuler(_solution.LaunchDirection, out var wantPitch, out var wantYaw);
        // the camera's own euler, not camtransform.forward: setcamposrot folds movement bob and
        // screen shake into the transform, and the shipped assist steers _rot for the same reason
        var current = camera._rot;
        var error = new Vector2(Mathf.DeltaAngle(current.x, wantPitch), Mathf.DeltaAngle(current.y, wantYaw));
        // looking-input scale is a game-specific unknown - unity has no counts-to-degrees constant
        // - so the multiplier is a slider and the overlay prints the live magnitude
        var manual = _manualOverride.Value ? camera.LookInput.magnitude * _manualOverrideScale.Value : 0f;
        _pendingAimDelta = AimChannels.Step(_aimStyle.Value, error, Time.deltaTime,
            _trackingSharpness.Value, _maxTurnSpeed.Value, manual);
    }

    // consumed rather than merely read, so a frame where onupdate did not run contributes nothing
    // and no delta is ever applied twice
    internal Vector2 ConsumeAimDelta()
    {
        var delta = _pendingAimDelta;
        _pendingAimDelta = Vector2.zero;
        return delta;
    }

    /// <summary>
    /// Engagement as of the last host update, re-confirmed against live state.
    /// </summary>
    // the camera patch needs this for the same reason the shoot prefix re-evaluates activation:
    // unity orders neither modmenuhost.update nor playercamera.update first, so on the frame the
    // aim key is released the camera can run first and consume a delta the host has not yet
    // invalidated. consume-on-read stops a delta being applied twice; it does not make a stale one
    // authorised, and under snap the stale one is a full correction applied after the player let go.
    // every precondition onupdate gated _engaged on is therefore re-read live, not just activation:
    // each one can go false in that same gap, and _engaged alone only records what was true when
    // the host last ran.
    //
    // the union below must stay identical to the one _engaged is assigned from. the only
    // difference between the two is that one is a frame snapshot and the other is re-read live
    internal bool EngagedNow()
    {
        if (!_engaged || !GameContext.IsInGame || MenuRenderer.IsOpen)
            return false;
        // and the same weapon the delta was solved for. playerholding.sethelditem can swap the held
        // item inside that gap, and a solution is weapon-specific - this is the pending-shot latch's
        // reason for storing its originating weapon, applied to the steering half
        var weapon = HeldWeaponNow();
        if (weapon == null || !ReferenceEquals(weapon, _weapon))
            return false;
        return EvaluateActivation(weapon) || SilentActiveFor(weapon);
    }

    /// <summary>
    /// Whether this mod may write to the camera right now, re-confirmed against live state.
    /// </summary>
    // the same live-re-read discipline as engagednow, against _steer instead. when this is false
    // and engagednow is true we lock and solve while contributing nothing to the view, which is
    // the whole of what silent aim asks the camera for.
    //
    // _steer deliberately does not mention the shot request: suspending an actively steering
    // aimbot for as long as the shot key is held would fight the correction it exists to make,
    // not preserve a still view
    internal bool SteerActiveNow()
    {
        if (!_steer || !GameContext.IsInGame || MenuRenderer.IsOpen)
            return false;
        var weapon = HeldWeaponNow();
        if (weapon == null || !ReferenceEquals(weapon, _weapon))
            return false;
        return EvaluateActivation(weapon) && !(EvaluateSilentArmed(weapon) && _silentFreesCamera.Value);
    }

    /// <summary>
    /// Recomputed from the live muzzle rather than reused from the frame snapshot, because the
    /// shoot prefix can run either side of our own OnUpdate.
    /// </summary>
    internal bool GateOpen(Weapon weapon, out float errorDegrees, out float thresholdDegrees)
    {
        // the spread cone is heavily weighted to its outside - the median angular deviation is
        // 0.74 of _spread and only 20% of pellets land inside half of it - so tightening this
        // below 0.5 aims at precision the weapon does not have, and would never open while the
        // recoil rig settles
        //
        // floored rather than used raw: a zero-spread weapon prefab would otherwise make the
        // threshold an exact zero, which the angle between two independently solved float vectors
        // never lands on, permanently gating that weapon's trigger shut under holdfireuntilsettled
        var spreadDegrees = weapon._spread > 0f ? weapon._spread : MinGateSpreadDegrees;
        thresholdDegrees = _gateFraction.Value * spreadDegrees;
        errorDegrees = float.MaxValue;
        if (!_solution.HasSolution)
            return false;
        errorDegrees = AimMath.AngleBetween(MuzzleForward(weapon), _solution.LaunchDirection);
        return errorDegrees <= thresholdDegrees;
    }

    /// <summary>
    /// Recomputed rather than snapshotted: FeatureManager.Tick runs from ModMenuHost.Update and
    /// Unity guarantees no execution order between that and Weapon.Update / PrimaryInput, both of
    /// which reach Shoot() directly.
    /// </summary>
    internal bool EvaluateActivation(Weapon weapon)
    {
        if (weapon == null)
            return false;
        switch (_activation.Value)
        {
            case ActivationMode.Always:
                return true;
            case ActivationMode.WhileAds:
                return weapon.IsAds;
            default:
                // a press captured by a rebind this frame is consumed for the whole frame
                return !HotkeyCapture.SuppressThisFrame && KeyPoll.IsPressed(_aimKey.Value);
        }
    }

    /// <summary>
    /// Whether silent aim is armed for this weapon right now. Re-read rather than snapshotted,
    /// for the same reason EvaluateActivation is.
    /// </summary>
    internal bool EvaluateSilentArmed(Weapon weapon)
    {
        if (weapon == null)
            return false;
        switch (_silentAim.Value)
        {
            case SilentAimMode.Always:
                return true;
            case SilentAimMode.WhileAds:
                return weapon.IsAds;
            case SilentAimMode.HoldKey:
                // a press captured by a rebind this frame is consumed for the whole frame
                return !HotkeyCapture.SuppressThisFrame && KeyPoll.IsPressed(_silentKey.Value);
            default:
                return false;
        }
    }

    // the hold-armed mode and the shot request are the same thing from the shot's point of view:
    // both mean "this shot is ours to bend"
    private bool SilentActiveFor(Weapon weapon)
        => EvaluateSilentArmed(weapon) || _silentShotRequested;

    internal Weapon HeldWeaponNow()
    {
        var player = GameContext.LocalPlayer;
        var holding = player != null ? player.Holding : null;
        var held = holding != null ? holding.HeldItem : null;
        return held != null ? held.Weapon : null;
    }

    internal void DropLock()
    {
        _lockedPlayer = null;
        _lockedCreature = null;
        _lockedPlayerInfo = null;
        _lockedCreatureInfo = null;
        _lockedAimPoint = Vector3.zero;
        _lockedVelocity.Reset();
        _solution = InterceptSolution.None;
        _pendingAimDelta = Vector2.zero;
        DiscardPendingShot();
    }

    private void DiscardPendingShot()
    {
        _pendingWeapon = null;
        _pendingExpiry = 0f;
    }

    // makes behaviour uniform across weapons: the game's own _queuedShoot already does this for
    // most of them, but a weapon with _noQueueingShots would otherwise eat the click outright.
    // returns whether shoot() was actually invoked, because the shot-request path needs that as a
    // recorded fact - no cooldown prefixes hascooldown() and forces it false, so "the weapon is on
    // cooldown now, therefore something already fired" is wrong whenever that feature is on
    private bool ReleasePendingShot()
    {
        if (_pendingWeapon == null)
            return false;
        if (Time.unscaledTime > _pendingExpiry || !HasLock || !_engaged
            || !ReferenceEquals(_pendingWeapon, _weapon))
        {
            DiscardPendingShot();
            return false;
        }
        // mirror shoot()'s own guard: firing while it would return early invents a shot
        if (_pendingWeapon.HasCooldown() || _pendingWeapon._isReloading || _pendingWeapon.Ammo == 0)
            return false;
        if (!GateOpen(_pendingWeapon, out _, out _))
            return false;

        var weapon = _pendingWeapon;
        // cleared BEFORE the call, because shoot() re-enters our own prefix
        DiscardPendingShot();
        weapon.Shoot();
        return true;
    }

    // holding the key repeats. no rate logic here on purpose: shoot() is attempted once per frame
    // and returns at its own guard unless the weapon is ready, exactly as weapon.update's own
    // full-auto branch does, so the cadence is _timeBetweenShots including attachment modifiers,
    // the shoot-anim lockout, the ammo decrement and the auto-reload at zero, all for free.
    // _fullAuto is deliberately not consulted - it restricts the human, not the mechanism - so a
    // semi-auto repeats at its own rate, which is visibly superhuman and accepted
    private void TrySilentShot()
    {
        if (!_silentShotRequested)
            return;
        var weapon = _weapon;
        var hasSolution = weapon != null && _solution.HasSolution;
        // hoisted out of the initialiser because it also gates the raycast below. mirrors shoot()'s
        // own guard exactly, so a request cannot invent a shot the game would have refused
        var weaponBusy = weapon != null
            && (weapon.HasCooldown() || weapon._isReloading || weapon.Ammo == 0);
        // gunclippingray dereferences four things unconditionally, and resolvemuzzle tolerates two
        // of them being null, so the components are tested before the ray rather than after.
        // decideshot refuses on nolock and weaponbusy before it reads either componentspresent or
        // barrelclipping, so on those frames both are unreachable and reporting them as false
        // cannot change a decision - it only deletes a real physics.raycast from the large majority
        // of the frames a held key produces
        var canTestClipping = HasLock && !weaponBusy && weapon != null && CanTestClipping(weapon);
        var inputs = new SilentShotInputs
        {
            HasWeapon = weapon != null,
            HasLock = HasLock,
            HasSolution = hasSolution,
            RedirectDegrees = hasSolution
                ? SilentAim.RedirectDegrees(MuzzleForward(weapon), _solution.LaunchDirection)
                : 0f,
            MaxRedirectDegrees = _silentMaxRedirect.Value,
            // still in the struct even though hascooldown() is the patched method, because it
            // still mirrors shoot()'s guard - it is just no longer load-bearing for the double-fire
            // case, which alreadyfiredthisframe now carries
            WeaponBusy = weaponBusy,
            AlreadyFiredThisFrame = _shotFiredThisFrame,
            ComponentsPresent = canTestClipping,
            // a clipping shot resolves instantly along firepoint.forward and then discards the
            // projectile, so firing here would burn a round on something no redirect can reach
            BarrelClipping = canTestClipping && weapon.GunClippingRay().transform != null,
        };
        var outcome = SilentAim.DecideShot(inputs);
        if (outcome != SilentShotOutcome.Corrected)
        {
            // no wasted round, and the overlay reports which condition it was - except for the two
            // refusals that are a held key's expected steady state rather than information, which
            // report on the edge frame only and otherwise leave the previous result standing
            if (SilentAim.ShouldRecord(outcome, _silentShotPressed))
                RecordShotOutcome(outcome, inputs.RedirectDegrees);
            return;
        }
        // not a second firing path: shoot() re-enters our own prefix, which arms the latch and
        // records the outcome, so press mode and hold mode converge on one redirect
        _shotFiredThisFrame = true;
        weapon.Shoot();
    }

    // gunclippingray dereferences attachments.firepoint AND holder.camobject unconditionally,
    // while resolvemuzzle deliberately tolerates a missing attachments or firepoint - so the
    // pipeline can reach a shot with either null
    private static bool CanTestClipping(Weapon weapon)
    {
        var attachments = weapon.Attachments;
        var holder = weapon.Holder;
        return attachments != null && attachments.FirePoint != null
            && holder != null && holder.CamObject != null;
    }

    private void RecordShotOutcome(SilentShotOutcome outcome, float degrees)
    {
        _lastShotOutcome = outcome;
        _lastShotRedirectDegrees = degrees;
    }

    // called from the shoot prefix, one line before shoot() itself computes the same `forward`
    // through the same sniper/firepoint branch - so `from` is exactly the axis the pellet cone is
    // about to be built around
    private void ArmRedirect(Weapon weapon)
    {
        DisarmRedirect();
        // Uncorrected, not Refused: this path is reached from the shoot prefix, where the shot is
        // already going out. it should be unreachable - maintainlock drops a lock it cannot solve -
        // but weapon.update can reach shoot() before our own onupdate, so it is guarded anyway
        if (!_solution.HasSolution)
        {
            RecordShotOutcome(SilentShotOutcome.UncorrectedNoSolution, 0f);
            return;
        }
        var from = MuzzleForward(weapon);
        var degrees = SilentAim.RedirectDegrees(from, _solution.LaunchDirection);
        // written as !(<=) rather than (>) for the same reason decideshot is: every comparison
        // against nan is false, so a nan angle would otherwise arm and be reported as corrected
        // while redirect fails closed and leaves the velocity alone
        if (!(degrees <= ClampedMaxRedirect))
        {
            // over the cap the shot fires uncorrected rather than being held: decision #8, the
            // feature never silently eats your click
            RecordShotOutcome(SilentShotOutcome.UncorrectedOverCap, degrees);
            return;
        }
        // shoot() applies a clipping hit along firepoint.forward at :276-292 and only then builds
        // the velocity array at :295-305, so the damage is already dealt by the time a redirect
        // could exist. reported rather than silently claimed as a correction that did not happen
        if (CanTestClipping(weapon) && weapon.GunClippingRay().transform != null)
        {
            RecordShotOutcome(SilentShotOutcome.UncorrectedClipping, degrees);
            return;
        }
        _redirectWeapon = weapon;
        _redirectFrom = from;
        _redirectTo = _solution.LaunchDirection;
        RecordShotOutcome(SilentShotOutcome.Corrected, degrees);
    }

    private void DisarmRedirect()
    {
        _redirectWeapon = null;
        _redirectFrom = Vector3.zero;
        _redirectTo = Vector3.zero;
        // the buffer itself is kept and reused; only the arming flags are cleared, so a later
        // server prefix outside a shot window can never read a stale saved velocity
        _decoySingleArmed = false;
        _decoyManyArmed = false;
    }

    // isLocal does NOT mean "a player weapon fired this": albatross.cs:211 and bowheadwhale.cs:359
    // both pass isLocal: true with player.localplayer. one reference comparison against
    // weaponinfo.weapon rejects that whole family by construction.
    //
    // what it does not survive is a nested spawn using the SAME weaponinfo, which would consume
    // the latch before the shot that armed it. that gap is accepted rather than solved: both npc
    // callers run from coroutines, which cannot interleave inside the synchronous body of
    // weapon.shoot, and nothing else spawns a projectile inside that window. the finalizer is what
    // bounds the damage if a third-party patch ever appears that does
    //
    // the held-weapon check is redundant with engagednow, which already required it - kept as a
    // cheap belt-and-braces and ordered last so it rarely evaluates
    private bool RedirectApplies(WeaponInfo weaponInfo, bool isLocal)
        => _redirectWeapon != null && isLocal && weaponInfo != null
            && ReferenceEquals(weaponInfo.Weapon, _redirectWeapon)
            && ReferenceEquals(HeldWeaponNow(), _redirectWeapon);

    private void RedirectOne(WeaponInfo weaponInfo, bool isLocal, ref Vector3 velocity)
    {
        if (!RedirectApplies(weaponInfo, isLocal))
            return;
        if (_silentDecoyShots.Value)
        {
            _decoySingle = velocity;
            _decoySingleArmed = true;
        }
        velocity = SilentAim.Redirect(_redirectFrom, _redirectTo, velocity);
    }

    // rotating the whole cone keeps every pellet's offset from the axis intact and merely
    // re-centres the axis. this is not a no-spread cheat and must not become one by accident
    private void RedirectMany(WeaponInfo weaponInfo, bool isLocal, Vector3[] velocities)
    {
        if (velocities == null || velocities.Length == 0)
            return;
        if (!RedirectApplies(weaponInfo, isLocal))
            return;
        if (_silentDecoyShots.Value)
        {
            // a COPY, never an alias: the array below is the very one projectilemanager is about
            // to loop over, so pointing the wire at it would send the redirected pellets instead
            if (_decoyMany == null || _decoyMany.Length != velocities.Length)
                _decoyMany = new Vector3[velocities.Length];
            System.Array.Copy(velocities, _decoyMany, velocities.Length);
            _decoyManyArmed = true;
        }
        for (var i = 0; i < velocities.Length; i++)
            velocities[i] = SilentAim.Redirect(_redirectFrom, _redirectTo, velocities[i]);
    }

    private void SuppressCurrentTarget()
    {
        _suppressedTarget = _lockedPlayer != null ? (object)_lockedPlayer : _lockedCreature;
        _suppressUntil = Time.unscaledTime + _scanInterval.Value;
    }

    private bool IsSuppressed(CandidateHandle handle)
    {
        if (_suppressedTarget == null || Time.unscaledTime >= _suppressUntil)
            return false;
        var subject = handle.Player != null ? (object)handle.Player.Player : handle.Creature?.Creature;
        return subject != null && ReferenceEquals(subject, _suppressedTarget);
    }

    // the same condition weapon.shoot uses, so the solve, the steer and the gate all sit on one
    // origin and the sniper case falls out with no special-casing. steering the camera along a
    // direction solved from the muzzle carries the camera-to-muzzle parallax, about 0.5 degrees at
    // 60 m - an order of magnitude inside the gate - and next frame's muzzle moves with the camera,
    // so it is a converging fixed-point iteration rather than a standing error
    private void ResolveMuzzle(PlayerCamera camera)
    {
        var attachments = _weapon.Attachments;
        var cam = camera.CamTransform;
        if (attachments != null && attachments.UseSniperUi && _weapon._aimPercent > 0.9f)
        {
            _origin = cam.position + cam.forward * _weapon._modelForwardLength;
            _forward = cam.forward;
            return;
        }
        var firePoint = attachments != null ? attachments.FirePoint : null;
        if (firePoint == null)
        {
            _origin = cam.position;
            _forward = cam.forward;
            return;
        }
        _origin = firePoint.position;
        _forward = firePoint.forward;
    }

    private Vector3 MuzzleForward(Weapon weapon)
    {
        var player = GameContext.LocalPlayer;
        var camera = player != null ? player.Camera : null;
        var attachments = weapon.Attachments;
        if (camera != null && attachments != null && attachments.UseSniperUi && weapon._aimPercent > 0.9f)
            return camera.CamTransform.forward;
        var firePoint = attachments != null ? attachments.FirePoint : null;
        if (firePoint != null)
            return firePoint.forward;
        return camera != null ? camera.CamTransform.forward : _forward;
    }

    // the game's own test, from playeraimassist.istargetobstructed. note the mask is level | boat:
    // water is in neither, which is why the submerged filter has to exist separately
    private static bool IsObstructed(Vector3 origin, Vector3 target)
        => Physics.Linecast(origin, target,
            (int)GameInfo.LevelLayer | (int)GameInfo.BoatLayer, QueryTriggerInteraction.Ignore);

    // watermanager.waterheight dereferences a static instance; in a scene without water that would
    // fault the feature out rather than simply not filtering. the flat plane is the right one:
    // getwaterheight's gerstner displacement is what the surface renders at, but the projectile
    // retirement test reads the flat static
    private static float WaterRetirementPlane()
        => WaterManager._instance != null ? WaterManager.WaterHeight - 0.5f : float.NegativeInfinity;

    private static PlayerInfo FindPlayer(global::Player player)
    {
        foreach (var info in PlayerCache.Remote)
            if (ReferenceEquals(info.Player, player))
                return info;
        return null;
    }

    private static CreatureInfo FindCreature(Creature creature)
    {
        foreach (var info in CreatureCache.Live)
            if (ReferenceEquals(info.Creature, creature))
                return info;
        return null;
    }

    // applyaimassist is called unconditionally from playercamera.update - the controller-and-ads
    // gate lives inside getrotationdelta, not at the call site - so this runs for mouse players
    // too. frame order is controllerrotation, applyaimassist, ..., mousemovement, setcamposrot, so
    // an injected delta still passes through the +/-90 pitch clamp and recoil before commit
    [HarmonyPatch(typeof(PlayerCamera), "ApplyAimAssist")]
    private static class ApplyAimAssistPatch
    {
        // the shipped assist has to be suppressed while WE are steering or the two pull against
        // each other: the body is `_rot += getrotationdelta(...)`, and that delta steers at the
        // creature's current position with no lead and no drop, from its own findbesttarget.
        //
        // scoped to steering rather than engagement since silent aim: when we contribute no delta
        // there is nothing to pull against, and the angle the shipped assist perturbs is no longer
        // gated on. it is not inert though - it writes straight into _rot, and buildcontext scores
        // candidates from that same _rot, so inside its controller-plus-ads window it can still
        // shift which target we pick
        private static bool Prefix(PlayerCamera __instance)
        {
            var self = Instance;
            if (self == null || !self.IsEnabled)
                return true;
            // ownership first, activation second: update carries no local-owner check and harmony
            // patches every playercamera instance, so a prefix scoped only by activation would
            // suppress the shipped assist on remote players' cameras too
            if (!IsLocalCamera(__instance))
                return true;
            // live rather than the frame snapshot, so a release does not buy one more frame of
            // suppression on top of one more frame of steering
            return !self.SteerActiveNow();
        }

        private static void Postfix(PlayerCamera __instance)
        {
            var self = Instance;
            if (self == null || !self.IsEnabled || !IsLocalCamera(__instance))
                return;
            // consumed either way so a stale delta cannot survive to a later frame, but applied
            // only while we are still the ones steering
            var delta = self.ConsumeAimDelta();
            if (!self.SteerActiveNow())
                return;
            // the last line of defence for _rot. aimchannels already fails closed on non-finite
            // input, so this only fires if a nan reaches the delta by some other route - but the
            // cost of being wrong here is a permanently nan camera rotation that no later finite
            // input, and no disabling of the feature, can recover
            if (!IsFinite(delta.x) || !IsFinite(delta.y))
                return;
            __instance._rot += (Vector3)delta;
        }

        // defensive rather than a proven bug: whether a remote player's playercamera is left
        // enabled is a prefab-level fact source cannot settle. it costs one reference comparison
        // and removes the whole question of writing local aim state into another player's _rot
        private static bool IsLocalCamera(PlayerCamera camera)
        {
            var player = GameContext.LocalPlayer;
            return player != null && ReferenceEquals(camera, player.Camera);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    // all three firing paths - primaryinput, the queued shot, and full-auto update - funnel
    // through the private shoot()
    [HarmonyPatch(typeof(Weapon), "Shoot")]
    private static class ShootPatch
    {
        private static bool Prefix(Weapon __instance)
        {
            var self = Instance;
            if (self == null || !self.IsEnabled)
                return true;
            return self.OnShootAttempt(__instance);
        }

        // a finalizer runs after postfixes AND on exceptions, which is what guarantees an armed
        // latch can never leak past this call onto a bird's or the whale boss's projectile.
        // deliberately NOT gated on isenabled, unlike every other patch body here: a feature
        // disabled between the prefix and this point must still clear its own latch. void return,
        // so a thrown exception continues to propagate rather than being swallowed
        private static void Finalizer()
        {
            Instance?.DisarmRedirect();
        }
    }

    // the injection point. weapon.shoot()'s `forward` is a local with no hook, so the cone is
    // rotated here instead - after it has been built, before the projectile is constructed from it
    [HarmonyPatch(typeof(ProjectileManager), nameof(ProjectileManager.AddProjectile))]
    private static class AddProjectilePatch
    {
        private static void Prefix(WeaponInfo weaponInfo, bool isLocal, ref Vector3 velocity)
        {
            var self = Instance;
            if (self == null || !self.IsEnabled)
                return;
            self.RedirectOne(weaponInfo, isLocal, ref velocity);
        }

        // not gated on isenabled, for the same reason the shoot finalizer is not
        private static void Postfix()
        {
            Instance?.DisarmRedirect();
        }
    }

    // the multi-pellet path; shoot() picks it whenever _projectileCountPerShot > 1
    // projectilemanager.receiveaddprojectiles also reaches here for every REMOTE projectile in a
    // lobby, always with isLocal false - redirectapplies rejects those, but the postfix still runs
    [HarmonyPatch(typeof(ProjectileManager), nameof(ProjectileManager.AddProjectiles))]
    private static class AddProjectilesPatch
    {
        // no `ref`: the body reads the same array instance, so rewriting it in place is enough
        private static void Prefix(WeaponInfo weaponInfo, bool isLocal, Vector3[] velocities)
        {
            var self = Instance;
            if (self == null || !self.IsEnabled)
                return;
            self.RedirectMany(weaponInfo, isLocal, velocities);
        }

        private static void Postfix()
        {
            Instance?.DisarmRedirect();
        }
    }

    // the decoy: what goes on the wire. the local projectile - the only one that applies damage -
    // keeps the redirected velocity, so remote clients see the shot the camera was pointing at
    [HarmonyPatch(typeof(Server), nameof(Server.AddProjectile))]
    private static class ServerAddProjectilePatch
    {
        private static void Prefix(ref Vector3 vel)
        {
            var self = Instance;
            if (self == null || !self.IsEnabled || !self._decoySingleArmed)
                return;
            vel = self._decoySingle;
        }
    }

    [HarmonyPatch(typeof(Server), nameof(Server.AddProjectiles))]
    private static class ServerAddProjectilesPatch
    {
        // `ref` on the array, unlike the projectilemanager side: the parameter is repointed at the
        // saved copy rather than mutated, precisely so the array projectilemanager is looping over
        // keeps its redirected values
        private static void Prefix(ref Vector3[] velocities)
        {
            var self = Instance;
            if (self == null || !self.IsEnabled || !self._decoyManyArmed || self._decoyMany == null)
                return;
            velocities = self._decoyMany;
        }
    }

    /// <summary>Returns false to block the shot.</summary>
    private bool OnShootAttempt(Weapon weapon)
    {
        // fail any precondition and we allow: the feature must never silently stop you shooting at
        // something it is not tracking
        if (weapon == null)
            return true;
        // harmony patches every weapon instance; only the one in our own hands is ours to gate or
        // redirect, and it must also be the weapon _solution was solved for. engagednow carries
        // that identity check together with the live in-game, menu and activation re-reads, and all
        // of it is re-evaluated here rather than read from the frame snapshot for one reason: unity
        // orders neither modmenuhost.update nor weapon.update first.
        //
        // on the frame the aim key is released, weapon.update can run first and see a stale
        // activation: the prefix would take ownership of a queued shot, clear _queuedShoot and arm
        // the latch, and then onupdate would observe the deactivation and discard it - destroying a
        // shot the player is owed. and on the frame playerholding.sethelditem swaps the held item,
        // the new weapon is legitimately "held" while _solution still belongs to the old one, so
        // gateopen would measure this weapon's muzzle against the other weapon's launch direction
        if (!ReferenceEquals(weapon, _weapon) || !EngagedNow())
            return true;
        if (!HasLock)
            return true;

        // step 1 - if shoot() would return at its own guard, allow and touch nothing. weapon.update
        // keeps calling shoot() while _queuedShoot is set INCLUDING during cooldown, and on those
        // calls shoot() returns at :247 without clearing the bit at :249. blocking such a call and
        // clearing _queuedShoot while declining to arm the latch would make the queued shot vanish
        if (weapon.HasCooldown() || weapon._isReloading || weapon.Ammo == 0)
            return true;

        // step 2 - silent aim REPLACES the settle gate rather than passing through it. the gate
        // exists to wait out muzzle divergence and silent aim's premise is that muzzle divergence
        // stopped mattering, so the shot goes out now and the projectile is bent instead. armed and
        // over-cap both land here: over the cap armredirect declines to arm and the shot simply
        // fires uncorrected, which is decision #8 again
        if (SilentActiveFor(weapon))
        {
            ArmRedirect(weapon);
            // a latched stage-a shot must not discharge behind a silent one. unconditional here,
            // unlike the gate-open step below: a silent shot supersedes any latch, whichever
            // weapon it was recorded against
            DiscardPendingShot();
            return true;
        }

        if (!_holdFireUntilSettled.Value)
            return true;

        if (!GateOpen(weapon, out _, out _))
        {
            // step 3 - block. the bit is cleared here because a prefix returning false skips the
            // body, so _queuedShoot survives and the weapon would discharge the moment we stop
            // blocking at all - including on lock loss and deactivation, where the promise is that
            // the weapon returns to fully manual control on the same frame. the intent moves into
            // the latch so it lives in exactly one place
            weapon._queuedShoot = false;
            if (_pendingShotWindow.Value > 0f)
            {
                _pendingWeapon = weapon;
                _pendingExpiry = Time.unscaledTime + _pendingShotWindow.Value;
            }
            else
            {
                // window 0 disables the latch, so the blocked shot is dropped. the bit is still
                // cleared, because leaving it live is what breaks the same-frame promise above
                DiscardPendingShot();
            }
            return false;
        }

        // step 4 - the gate is open, so allow, and consume any latch for this weapon first. if
        // weapon.update reached shoot() before us on the frame the gate opened, the original fires
        // and clears _queuedShoot at :249 while our latch stays armed; onupdate would then see the
        // cooldown, keep the latch, and fire a second unasked-for shot once it expires
        if (ReferenceEquals(_pendingWeapon, weapon))
            DiscardPendingShot();
        return true;
    }
}
