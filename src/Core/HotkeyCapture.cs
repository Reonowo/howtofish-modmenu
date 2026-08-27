using HowToFish.ModMenu.Core.Settings;
using UnityEngine.InputSystem;

namespace HowToFish.ModMenu.Core;

// rebind capture: while active it suppresses the menu toggle check and hotkey polling,
// and the captured press is consumed for the whole frame
public static class HotkeyCapture
{
    private static Setting<Key> _target;

    public static bool Active => _target != null;
    public static bool CapturedThisFrame { get; private set; }
    public static bool SuppressThisFrame => Active || CapturedThisFrame;

    public static bool IsCapturing(Setting<Key> setting) => ReferenceEquals(_target, setting);

    public static void Begin(Setting<Key> setting) => _target = setting;

    public static void Cancel() => _target = null;

    // must run first in host update
    public static void Tick()
    {
        CapturedThisFrame = false;
        if (_target == null)
            return;
        var keyboard = Keyboard.current;
        if (keyboard == null)
            return;
        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            Assign(Key.None);  // escape clears the binding
            return;
        }
        foreach (var control in keyboard.allKeys)
        {
            if (!control.wasPressedThisFrame)
                continue;
            var key = control.keyCode;
            if (key == Key.None || key == Key.Escape)
                continue;
            Assign(key);
            return;
        }
    }

    private static void Assign(Key key)
    {
        try
        {
            _target.Value = key;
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
