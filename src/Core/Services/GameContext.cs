using System;
using UnityEngine;

namespace HowToFish.ModMenu.Core.Services;

// every game-specific type lookup is quarantined here; accessors validate on every read and
// lazily reacquire, so no scene or fishnet callbacks are needed
public static class GameContext
{
    private const float MouseLockWarningThrottleSeconds = 5f;
    private const float InputWarningThrottleSeconds = 5f;

    private static Camera _camera;
    private static float _nextMouseLockWarning;
    private static float _nextInputWarning;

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

    // the game's own playerinput component. gameinfo.input dereferences a static instance the game
    // never null-checks (gameinfo.cs:150), so this is guarded and throttled exactly like
    // setgamemouselocked above.
    // the two calls are asymmetric: deactivateinput disables only playerinput's CURRENT action map,
    // while activateinput re-enables that map (or switches to the default one when there is none).
    // that asymmetry is why the arming read below is isgameplayinputenabled and not inputisactive
    public static void SetGameplayInputEnabled(bool enabled)
    {
        try
        {
            var input = GameInfo.Input;
            if (input == null)
                return;
            if (enabled)
                input.ActivateInput();
            else
                input.DeactivateInput();
        }
        catch (Exception e)
        {
            // inputblocker re-asserts this every frame the menu is open, so throttle the warning
            if (Time.unscaledTime < _nextInputWarning)
                return;
            _nextInputWarning = Time.unscaledTime + InputWarningThrottleSeconds;
            Plugin.Logger.LogWarning($"gameplay input toggle failed: {e.Message}");
        }
    }

    // whether the gameplay action map is ENABLED right now. deliberately not playerinput's
    // inputisactive flag, which answers a different question and diverges from this one in both
    // directions:
    //   - our own deactivateinput() clears inputisactive every frame the menu is open, so an
    //     inputisactive read is false for a reason that has nothing to do with the game
    //   - the shipped rebind ui disables the whole action map for the length of an interactive
    //     rebind and re-enables it in its cleanup (rebindactionui.cs:297-299 and :344-353) without
    //     ever touching inputisactive. reading inputisactive there reports live input while the map
    //     is off, so the menu would "restore" input in the middle of a rebind and fire gameplay
    //     actions from the very keypress the user is trying to bind
    // reading the map instead is correct in both, and it also self-heals: when a rebind finishes
    // while the menu is still open, enforce sees the map enabled again and re-arms the restore.
    // nothing in assembly-csharp reads inputisactive, so leaving it false while the map is enabled
    // is inert. false also covers gameinfo._instance not existing yet, e.g. at the game's own main
    // menu before a level has loaded
    public static bool IsGameplayInputEnabled
    {
        get
        {
            try
            {
                var input = GameInfo.Input;
                var map = input != null ? input.currentActionMap : null;
                return map != null && map.enabled;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
