using HowToFish.ModMenu.Core.Services;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

// v1: cursor enforcement + the game's own mouse-lock toggle (which also stops camera look).
// escalation point if the smoke test still shows gameplay input while the menu is open:
// disable the player's inputsystem action maps here on open and re-enable on close
public static class InputBlocker
{
    private static bool _reLockOnClose;

    public static void OnMenuToggled(bool open)
    {
        if (open)
        {
            // remember whether gameplay owned a hard-locked cursor before the menu took over;
            // confined deliberately does not count - re-locking would not restore confined anyway
            _reLockOnClose = Cursor.lockState == CursorLockMode.Locked;
            GameContext.SetGameMouseLocked(false);
            return;
        }
        // re-lock only when gameplay owned a locked cursor before opening: cursor-driven
        // states (game main menu, in-game screens) keep their cursor untouched
        if (_reLockOnClose && GameContext.IsInGame)
            GameContext.SetGameMouseLocked(true);
    }

    // runs every lateupdate while the menu is open, winning against game re-locks
    public static void Enforce()
    {
        if (!MenuRenderer.IsOpen)
            return;
        // the game re-locks on every click via playercamera.mouseclick, so one-shot unlocking on open is not enough
        GameContext.SetGameMouseLocked(false);
        if (Cursor.lockState != CursorLockMode.None)
            Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible)
            Cursor.visible = true;
    }
}
