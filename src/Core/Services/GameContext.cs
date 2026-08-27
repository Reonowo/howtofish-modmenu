using System;
using UnityEngine;

namespace HowToFish.ModMenu.Core.Services;

// every game-specific type lookup is quarantined here; accessors validate on every read and
// lazily reacquire, so no scene or fishnet callbacks are needed
public static class GameContext
{
    private const float MouseLockWarningThrottleSeconds = 5f;

    private static Camera _camera;
    private static float _nextMouseLockWarning;

    public static Player LocalPlayer
    {
        get
        {
            var player = Player.LocalPlayer;
            // unity fake-null covers destroyed, isactiveandenabled covers disabled, and
            // isspawned covers despawned-but-alive (the same liveness standard as playercache)
            return player != null && player.isActiveAndEnabled && player.IsSpawned ? player : null;
        }
    }

    public static bool IsInGame => !MainMenuManager.IsInMenu && LocalPlayer != null;

    public static Camera MainCamera
    {
        get
        {
            // ownership is validated on every read: while a local player exists, its camera is
            // authoritative, so a respawn/camera swap can never leave a stale-but-active cache
            var player = LocalPlayer;
            if (player != null && player.Camera != null)
            {
                var owned = player.Camera.Cam;
                if (owned != null && owned.isActiveAndEnabled)
                    return owned;  // never cached: the cache must not serve a stale owned camera
            }
            // no owned camera: the cache only ever holds camera.main fallback results
            if (_camera != null && _camera.isActiveAndEnabled)
                return _camera;
            return _camera = Camera.main;
        }
    }

    public static bool WorldToScreen(Vector3 world, out Vector2 screen)
    {
        screen = default;
        var camera = MainCamera;
        if (camera == null)
            return false;
        var projected = camera.WorldToScreenPoint(world);
        if (projected.z <= 0f)
            return false;  // behind the camera
        screen = new Vector2(projected.x, Screen.height - projected.y);  // imgui y grows down
        return true;
    }

    // the game's own mouse-lock pathway: unlocking also zeroes camera look input,
    // so the camera does not spin while the menu is open
    public static void SetGameMouseLocked(bool locked)
    {
        try
        {
            PlayerCamera.ToggleMouse(!locked);
        }
        catch (Exception e)
        {
            // inputblocker re-asserts this every frame the menu is open, so throttle the warning
            // the same way featuremanager throttles its per-frame fault logging
            if (Time.unscaledTime < _nextMouseLockWarning)
                return;
            _nextMouseLockWarning = Time.unscaledTime + MouseLockWarningThrottleSeconds;
            Plugin.Logger.LogWarning($"togglemouse failed: {e.Message}");
        }
    }
}
