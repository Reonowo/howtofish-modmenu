using HarmonyLib;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace HowToFish.ModMenu.UI;

// menu-wide font resolution, owned by no feature. unity 6's imgui turns guistyle.font into a
// textcore fontasset through TextSettings.GetCachedFontAsset, and that lookup can only build one
// two ways: from a font carrying embedded data, or from an installed os family named by font.name.
// the bundled face is neither, so this prefix is the single seam through which a fontasset the
// plugin rasterized itself can enter the imgui text path.
// applied by featuremanager's shared-patch stage. unlike the other holder the body does NOT gate
// on menurenderer.isopen: the world pass draws name tags and the aimbot overlay with the same face
// while the menu is shut. it gates on font identity instead, which is narrower than either - every
// other font in the process, the game's included, falls straight through to the original
internal static class FontAssetPatches
{
    // internal method, so it is matched by name rather than by a typeof expression. a miss throws
    // at patch time, which faults the holder, surfaces in featuremanager.sharedpatchfault, and
    // drops Fonts to its os tier - which is why Fonts checks the holder applied before using a key
    [HarmonyPatch(typeof(TextSettings), "GetCachedFontAsset")]
    private static class GetCachedFontAssetPatch
    {
        private static bool Prefix(Font font, ref FontAsset __result)
        {
            if (!Fonts.IsKey(font))
                return true;
            __result = Fonts.Bundled;
            return false;
        }
    }
}
