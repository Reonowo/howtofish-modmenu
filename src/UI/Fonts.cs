using System;
using System.IO;
using BepInEx;
using HowToFish.ModMenu.Core;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;

namespace HowToFish.ModMenu.UI;

// unity 6 draws every imgui style through textcore: ConvertGUIStyleToGenerationSettings resolves
// guistyle.font to a textcore fontasset and returns early the moment that resolution yields null,
// so a face that fails to resolve produces no text at all rather than a fallback. a dynamic os font
// carries no font data, so FontAsset.CreateFontAsset(Font) fails LoadFontFace and re-resolves the
// family from font.name alone - the name array CreateDynamicFontFromOSFont accepts is never read
// past its first entry. that is how "Segoe UI Variable Text" (a windows 11 face) blanked the whole
// menu on a windows 10 machine while "Segoe UI" sat unused behind it in the same array.
//
// so the face travels with the plugin. textcore rasterizes a fontasset straight off a file path -
// no os installation, no unity import, no assetbundle - and a bare named font then serves as the
// imgui lookup key that FontAssetPatches maps back to it. three tiers, and unlike that array every
// one of them is reachable: bundled inter, then an os family verified present, then null for
// imgui's own legacyruntime face, which gets real os fallbacks of its own inside textcore
public static class Fonts
{
    private const string FaceResource = "HowToFish.ModMenu.Resources.Inter-Regular.ttf";

    // textcore's dynamic atlas records the path and re-reads the face as new glyphs are demanded,
    // so the extracted file has to outlive the load rather than be cleaned up after it
    private const string FaceFileName = "inter-regular.ttf";

    // 48 rather than the 90 textcore defaults to: nothing in the menu draws above 15pt at the
    // 1.75 ui scale, and a smaller sampling size keeps the sdf atlas from being mostly empty
    private const int SamplingPointSize = 48;

    // only consulted if the bundled face is unavailable. ordered best-first; each is checked
    // against the system list before use, because naming an absent one is the original bug
    private static readonly string[] OsCandidates = { "Segoe UI Variable Text", "Segoe UI", "Tahoma", "Arial" };

    private static Font _ui;
    private static FontAsset _bundled;
    private static bool _resolved;

    // null is a legitimate answer at the end of all three tiers, not a swallowed failure: callers
    // leave guistyle.font alone and imgui uses its built-in face
    public static Font UI
    {
        get
        {
            if (_resolved)
                return _ui;
            _resolved = true;
            _ui = ResolveBundled();
            // unity's overloaded operator, so a destroyed or unconstructed face also drops a tier
            if (_ui == null)
                _ui = ResolveOsFont();
            return _ui;
        }
    }

    // the face FontAssetPatches hands imgui in place of the key font's own (absent) resolution
    internal static FontAsset Bundled => _bundled;

    // reference equality on purpose: this runs once per text draw, and unity's overloaded == would
    // pay a native alive-check on the hot path to answer a question about object identity
    internal static bool IsKey(Font font) => _bundled != null && ReferenceEquals(font, _ui);

    private static Font ResolveBundled()
    {
        // the bundled face is reachable only through that holder's prefix. if it faulted, handing
        // out the key font would blank the menu exactly the way the os font did, so the tier is
        // skipped rather than trusted - Init applies shared patches long before the first OnGUI
        if (!FeatureManager.SharedPatchHolderApplied(typeof(FontAssetPatches)))
        {
            FeatureManager.Log?.LogWarning("font patch holder did not apply, falling back to an os face");
            return null;
        }

        string path;
        try
        {
            path = ExtractFace();
        }
        catch (Exception e)
        {
            FeatureManager.Log?.LogWarning($"could not unpack the bundled ui face: {e.Message}");
            return null;
        }

        _bundled = FontAsset.CreateFontAsset(path, 0, SamplingPointSize, 9, GlyphRenderMode.SDFAA, 1024, 1024);
        if (_bundled == null)
        {
            FeatureManager.Log?.LogWarning($"textcore could not rasterize the bundled ui face at {path}");
            return null;
        }

        // the asset, its material and its atlas pages are runtime-created objects the menu holds
        // for the whole session; hideanddontsave keeps a scene load or an unused-asset sweep off
        // them, and the atlas is what every glyph rasterized so far lives in
        Keep(_bundled);
        Keep(_bundled.material);
        if (_bundled.atlasTextures != null)
            foreach (var page in _bundled.atlasTextures)
                Keep(page);

        // carries no font data and is never rasterized: it exists so guistyle.font has a
        // unityengine.font to hold, and so the textcore lookup has something to key the face on
        var key = new Font("HowToFish UI");
        Keep(key);
        FeatureManager.Log?.LogInfo("ui face: bundled inter regular");
        return key;
    }

    private static Font ResolveOsFont()
    {
        string[] installed;
        try
        {
            installed = FontEngine.GetSystemFontNames();
        }
        catch (Exception e)
        {
            FeatureManager.Log?.LogWarning($"could not read the system font list: {e.Message}");
            installed = null;
        }

        foreach (string candidate in OsCandidates)
        {
            if (!Installed(installed, candidate))
                continue;
            Font os;
            try
            {
                os = Font.CreateDynamicFontFromOSFont(candidate, 16);
            }
            catch (Exception e)
            {
                FeatureManager.Log?.LogWarning($"os font '{candidate}' failed to open: {e.Message}");
                continue;
            }
            if (os == null)
                continue;
            Keep(os);
            FeatureManager.Log?.LogInfo($"ui face: os font '{candidate}'");
            return os;
        }

        FeatureManager.Log?.LogWarning("no bundled or os ui face resolved, using imgui's built-in face");
        return null;
    }

    // matched against textcore's own system list rather than the legacy enumeration, because
    // TryGetSystemFontReference - the call that decides whether a name resolves - reads this one
    private static bool Installed(string[] names, string candidate)
    {
        if (names == null)
            return false;
        foreach (string name in names)
            if (string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    // rewritten whenever the length differs, so a plugin update replaces a stale extraction that a
    // plain exists check would keep forever
    private static string ExtractFace()
    {
        string dir = Path.Combine(Paths.CachePath, "howtofish.modmenu");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, FaceFileName);

        using Stream source = typeof(Fonts).Assembly.GetManifestResourceStream(FaceResource);
        if (source == null)
            throw new InvalidOperationException($"embedded resource '{FaceResource}' is missing from the plugin");
        if (File.Exists(path) && new FileInfo(path).Length == source.Length)
            return path;

        using FileStream target = File.Create(path);
        source.CopyTo(target);
        return path;
    }

    private static void Keep(UnityEngine.Object created)
    {
        if (created != null)
            created.hideFlags = HideFlags.HideAndDontSave;
    }
}
