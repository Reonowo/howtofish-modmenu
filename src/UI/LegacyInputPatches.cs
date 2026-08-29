using HarmonyLib;

namespace HowToFish.ModMenu.UI;

// menu-wide input safety, owned by no feature. the two game sites below read the LEGACY input
// class, which disabling the new inputsystem's action maps cannot cover, and imgui cannot swallow
// the keys either: ongui runs after update, so the game has already observed the keystroke by the
// time a text field could consume it. a harmony prefix is the only mechanism left.
// applied by featuremanager's shared-patch stage; the bodies gate on the menu being open, not on
// any feature, so menu-wide input safety does not depend on one feature's startup health.
// this file is the single documented exception to "game types only in src/Core/Services/"
internal static class LegacyInputPatches
{
    // return is the natural key to press after typing a search query, is gated on nothing but
    // pause/thinking/server, and opens the game's chat box, which then competes for the keyboard.
    // the skipped body's only other statement writes chatmanager.istypingdelayed, which has zero
    // readers anywhere in assembly-csharp, so freezing it is provably inert
    [HarmonyPatch(typeof(ChatManager), "Update")]
    private static class ChatManagerUpdatePatch
    {
        private static bool Prefix() => !MenuRenderer.IsOpen;
    }

    // '.' toggles every decal in the world, with no gate of any kind
    [HarmonyPatch(typeof(DecalManager), "Update")]
    private static class DecalManagerUpdatePatch
    {
        private static bool Prefix() => !MenuRenderer.IsOpen;
    }
}
