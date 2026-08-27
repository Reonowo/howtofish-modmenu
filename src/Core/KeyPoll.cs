using UnityEngine.InputSystem;

namespace HowToFish.ModMenu.Core;

// keyboard.current[key] throws for key.none and a few synthetic enum members,
// so every config-sourced key read goes through these guards
public static class KeyPoll
{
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
