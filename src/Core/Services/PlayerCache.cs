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
}

// periodic remote-player scan shared by nametags/esp/aimbot; rescan every 0.5 s,
// cheap per-frame refresh of distance/death/liveness in between
public static class PlayerCache
{
    private const float RescanInterval = 0.5f;

    private static readonly List<PlayerInfo> _remote = new List<PlayerInfo>();
    private static float _nextScan;

    public static IReadOnlyList<PlayerInfo> Remote => _remote;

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
        }
    }

    // liveness, not just destruction: pooled, disabled, or despawned-but-alive objects drop out
    private static bool IsLive(Player player)
        => player != null && player.gameObject.activeInHierarchy && player.IsSpawned;
}
