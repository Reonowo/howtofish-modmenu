using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Services;
using HowToFish.ModMenu.Core.Settings;
using HowToFish.ModMenu.UI;
using UnityEngine.InputSystem;

namespace HowToFish.ModMenu.Features.Player;

public sealed class ZoomFeature : Feature<ZoomFeature>
{
    public override string Name => "Zoom";
    public override Tab Tab => Tab.Player;
    public override string Description => "hold a key to zoom the camera";
    public override MenuIcon Icon => MenuIcon.Search;

    private readonly Setting<Bind> _holdKey;
    private readonly Setting<float> _zoomFov;
    private bool _zooming;

    public ZoomFeature()
    {
        // hold behavior is feature-local: the framework hotkey stays toggle-only
        _holdKey = HotkeySetting("HoldKey", Bind.FromKey(Key.C), "hold to zoom");
        _zoomFov = Slider("ZoomFov", 30f, 5f, 60f, "field of view while zooming");
    }

    // suppressthisframe (not just active): a press captured by rebind this frame is consumed
    // for the whole frame, so it must not start a zoom on the assign frame either.
    // the focus check is IN the conjunction and not an early return: _zooming is assigned only
    // here and cleared elsewhere only by ondisabled, while onlateupdate applies the fov whenever
    // it is true - so an early return would latch a held zoom. hold the key, click into a search
    // field, release, and the camera would stay zoomed until focus was lost
    public override void OnUpdate()
        => _zooming = !HotkeyCapture.SuppressThisFrame
                      && !Controls.AnyTextFieldFocused
                      && KeyPoll.IsPressed(_holdKey.Value);

    // lateupdate wins over playercamera.setfov, which runs from the game's update; on release
    // the game's own smoothing restores the normal fov next frame. this is the same slot future
    // aim writes use — the spec's lifecycle ordering caveat applies when the aimbot phase lands
    public override void OnLateUpdate()
    {
        if (!_zooming)
            return;
        // with no local player gamecontext falls back to camera.main, and playercamera.setfov only
        // ever restores the player camera, so a zoom written there would stick until a scene reload
        if (!GameContext.IsInGame)
            return;
        var camera = GameContext.MainCamera;
        if (camera != null)
            camera.fieldOfView = _zoomFov.Value;
    }

    public override void OnDisabled() => _zooming = false;
}
