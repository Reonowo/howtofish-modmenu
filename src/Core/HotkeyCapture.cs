using HowToFish.ModMenu.Core.Settings;
using UnityEngine.InputSystem;

namespace HowToFish.ModMenu.Core;

// rebind capture: while active it suppresses the menu toggle check and hotkey polling,
// and the captured press is consumed for the whole frame
public static class HotkeyCapture
{
    // left and right are excluded from binding entirely - the game owns them
    private static readonly MouseButton[] BindableMouseButtons =
        { MouseButton.Middle, MouseButton.Forward, MouseButton.Back };

    private static Setting<Bind> _target;

    public static bool Active => _target != null;
    public static bool CapturedThisFrame { get; private set; }
    public static bool SuppressThisFrame => Active || CapturedThisFrame;

    public static bool IsCapturing(Setting<Bind> setting) => ReferenceEquals(_target, setting);

    public static void Begin(Setting<Bind> setting) => _target = setting;

    public static void Cancel() => _target = null;

    // must run first in host update
    public static void Tick()
    {
        CapturedThisFrame = false;
        if (_target == null)
            return;
        // not an early return on a null keyboard: a rig with only a mouse must still be able to
        // bind one of the three side buttons
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                Assign(Bind.None);  // escape clears the binding
                return;
            }
            foreach (var control in keyboard.allKeys)
            {
                if (!control.wasPressedThisFrame)
                    continue;
                var key = control.keyCode;
                if (key == Key.None || key == Key.Escape)
                    continue;
                Assign(Bind.FromKey(key));
                return;
            }
        }
        foreach (var button in BindableMouseButtons)
        {
            var control = KeyPoll.MouseButtonControl(button);
            if (control == null || !control.wasPressedThisFrame)
                continue;
            Assign(Bind.FromMouse(button));
            return;
        }
    }

    private static void Assign(Bind bind)
    {
        try
        {
            _target.Value = bind;
            FeatureManager.SaveConfig();  // auto-save is off, so persist the rebind explicitly
        }
        catch (System.Exception e)
        {
            FeatureManager.Log?.LogError($"hotkey assign failed\n{e}");
        }
        _target = null;
        CapturedThisFrame = true;
    }
}
