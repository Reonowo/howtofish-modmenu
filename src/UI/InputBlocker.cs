using HowToFish.ModMenu.Core.Services;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

// cursor enforcement, the game's own mouse-lock toggle (which also stops camera look), and the
// action-map escalation the search box forced. this class deliberately names no game type: the
// playerinput handling lives behind gamecontext, like every other game lookup
public static class InputBlocker
{
    private static bool _reLockOnClose;
    private static bool _reActivateInputOnClose;

    public static void OnMenuToggled(bool open)
    {
        if (open)
        {
            // remember whether gameplay owned a hard-locked cursor before the menu took over;
            // confined deliberately does not count - re-locking would not restore confined anyway
            _reLockOnClose = Cursor.lockState == CursorLockMode.Locked;
            // the map's enabled state, not playerinput's inputisactive: an interactive rebind
            // disables the map while leaving inputisactive true, and restoring input under a rebind
            // would fire gameplay actions from the key being bound
            _reActivateInputOnClose = GameContext.IsGameplayInputEnabled;
            GameContext.SetGameMouseLocked(false);
            GameContext.SetGameplayInputEnabled(false);
            return;
        }
        if (_reActivateInputOnClose)
            GameContext.SetGameplayInputEnabled(true);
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
        // refreshed while open, not just captured on open, and checked BEFORE the re-assert below so
        // it can observe a map the game enabled since the last frame. two cases need it: input can
        // become available after the menu was opened (loading in from the main menu), and a rebind
        // that was in progress at open can finish while the menu is still up. without the refresh
        // either one leaves a stale false that strands gameplay with the action map disabled and
        // nothing in the game that would ever re-enable it
        if (GameContext.IsGameplayInputEnabled)
            _reActivateInputOnClose = true;
        // re-asserted per frame for the same reason: the game can reactivate input on a control
        // scheme change, and deactivating an already-disabled action map is a cheap no-op
        GameContext.SetGameplayInputEnabled(false);
        if (Cursor.lockState != CursorLockMode.None)
            Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible)
            Cursor.visible = true;
    }
}
