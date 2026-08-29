using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace HowToFish.ModMenu.Core;

// keyboard.current[key] throws for key.none and a few synthetic enum members,
// so every config-sourced key read goes through these guards
public static class KeyPoll
{
    public static bool WasPressed(Bind bind)
    {
        if (bind.Mouse != MouseButton.None)
        {
            var control = MouseButtonControl(bind.Mouse);
            return control != null && control.wasPressedThisFrame;
        }
        return WasPressed(bind.Key);
    }

    public static bool IsPressed(Bind bind)
    {
        if (bind.Mouse != MouseButton.None)
        {
            var control = MouseButtonControl(bind.Mouse);
            return control != null && control.isPressed;
        }
        return IsPressed(bind.Key);
    }

    // mouse.current is null when no mouse is attached, exactly as keyboard.current is. inputcontrol
    // is not a unityengine.object, so these are plain reference comparisons with no fake-null
    internal static ButtonControl MouseButtonControl(MouseButton button)
    {
        var mouse = Mouse.current;
        if (mouse == null)
            return null;
        switch (button)
        {
            case MouseButton.Middle:
                return mouse.middleButton;
            case MouseButton.Forward:
                return mouse.forwardButton;
            case MouseButton.Back:
                return mouse.backButton;
            default:
                return null;
        }
    }

    public static bool WasPressed(Key key)
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || key == Key.None)
            return false;
        try
        {
            var control = keyboard[key];
            return control != null && control.wasPressedThisFrame;
        }
        catch (System.ArgumentException)
        {
            return false;
        }
    }

    public static bool IsPressed(Key key)
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || key == Key.None)
            return false;
        try
        {
            var control = keyboard[key];
            return control != null && control.isPressed;
        }
        catch (System.ArgumentException)
        {
            return false;
        }
    }
}
