using System.Collections.Generic;
using UnityEngine;

namespace HowToFish.ModMenu.Core.Services;

public sealed class PlayerInfo
{
    public Player Player;
    public Transform Transform;  // remote body transform (otherplayer), position-synced
    public string Name;
    public bool IsDead;
    public float Distance;
    public bool OnBoat;
    public Vector3 BaseVelocity;    // otherplayer.velocity verbatim: boat-RELATIVE, not world
    public float HealthFraction;    // 0..1
}

// periodic remote-player scan shared by nametags/esp/aimbot; rescan every 0.5 s,
// cheap per-frame refresh of distance/death/liveness in between
public static class PlayerCache
{
    private const float RescanInterval = 0.5f;

    private static readonly List<PlayerInfo> _remote = new List<PlayerInfo>();
    private static float _nextScan;

    public static IReadOnlyList<PlayerInfo> Remote => _remote;

    /// <summary>
    /// The target's world velocity at a point on its body. Prefer this over
    /// <see cref="PlayerInfo.BaseVelocity"/> for anything that has to hit the collider.
    /// </summary>
    // otherplayer.velocity is boat-RELATIVE: calculatevelocity samples position through
    // visualboat.inversetransformpoint while aboard and then only rotates the derivative back with
    // transformdirection - orientation is restored, the boat's own motion is not. so a player
    // standing still on a moving deck reports zero while the collider we have to hit travels with
    // the boat, and weapon.shoot launches at forward * projspeed inheriting nothing from it
    public static Vector3 WorldVelocityAt(PlayerInfo info, Vector3 point)
        => info == null ? Vector3.zero : info.BaseVelocity + BoatVelocityAt(info, point);

    /// <summary>The boat half of the world velocity alone, for the debug overlay's split.</summary>
    public static Vector3 BoatVelocityAt(PlayerInfo info, Vector3 point)
    {
        if (info == null || !info.OnBoat)
            return Vector3.zero;
        var boat = BoatManager.Boat;
        if (boat == null)
            return Vector3.zero;
        // boat.velocity/angularvelocity/centerofmass, NOT hiddenphysicsrig.getpointvelocity: boat
        // sets the rig kinematic on every client that is not the server, so the rig's velocities
        // read zero there and the whole correction would silently vanish on exactly the machines
        // that need it. the three boat properties are maintained in both roles.
        // angularvelocity is already radians/second, so it feeds cross directly
        return boat.Velocity + Vector3.Cross(boat.AngularVelocity, point - boat.CenterOfMass);
    }

    public static void Tick()
    {
        if (!GameContext.IsInGame)
        {
            if (_remote.Count > 0)
                _remote.Clear();
            return;
        }
        if (Time.unscaledTime >= _nextScan)
        {
            _nextScan = Time.unscaledTime + RescanInterval;
            Rescan();
        }
        RefreshPerFrame();
    }

    private static void Rescan()
    {
        _remote.Clear();
        foreach (var player in PlayerManager.OtherPlayers)
        {
            if (!IsLive(player))
                continue;
            _remote.Add(new PlayerInfo
            {
                Player = player,
                Transform = player.Other != null ? player.Other.Transform : player.Transform,
                Name = string.IsNullOrEmpty(player.SteamName) ? "player" : player.SteamName,
            });
        }
    }

    private static void RefreshPerFrame()
    {
        var camera = GameContext.MainCamera;
        var origin = camera != null ? camera.transform.position : Vector3.zero;
        for (var i = _remote.Count - 1; i >= 0; i--)
        {
            var info = _remote[i];
            // the body transform can belong to a different gameobject (player.other) than the
            // network object islive checks, so its own active state is validated too
            if (!IsLive(info.Player) || info.Transform == null || !info.Transform.gameObject.activeInHierarchy)
            {
                _remote.RemoveAt(i);  // consumers never see a dead reference mid-interval
                continue;
            }
            info.IsDead = info.Player.Dying != null && info.Player.Dying.IsDead;
            info.Distance = Vector3.Distance(origin, info.Transform.position);
            var other = info.Player.Other;
            info.OnBoat = other != null && other.OnBoat;
            info.BaseVelocity = other != null ? other.Velocity : Vector3.zero;
            var vitals = info.Player.Vitals;
            info.HealthFraction = vitals != null ? Mathf.Clamp01(vitals.Health / 100f) : 1f;
        }
    }

    // liveness, not just destruction: pooled, disabled, or despawned-but-alive objects drop out
    private static bool IsLive(Player player)
        => player != null && player.gameObject.activeInHierarchy && player.IsSpawned;
}
