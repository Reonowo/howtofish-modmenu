using System.Collections.Generic;

namespace HowToFish.ModMenu.UI.Logic;

// the same normalization shape as spawnsearch, so the two search boxes in the menu behave
// identically: strip spaces, lowercase invariantly, substring contains
public static class MenuSearch
{
    public static string Normalize(string text)
        => string.IsNullOrEmpty(text) ? string.Empty : text.Replace(" ", string.Empty).ToLowerInvariant();

    // normalizedquery must already have been through normalize; the renderer does that once per
    // pass rather than once per row
    public static bool Matches(string text, string normalizedQuery)
    {
        if (string.IsNullOrEmpty(normalizedQuery))
            return true;
        return !string.IsNullOrEmpty(text) && Normalize(text).Contains(normalizedQuery);
    }

    // a card matches on its own name or on any declared setting key, because a user searching
    // "fov" is looking for the zoom card even though nothing in its name says so
    public static bool Matches(string featureName, IReadOnlyList<string> settingKeys, string normalizedQuery)
    {
        if (string.IsNullOrEmpty(normalizedQuery))
            return true;
        if (Matches(featureName, normalizedQuery))
            return true;
        if (settingKeys == null)
            return false;
        for (var i = 0; i < settingKeys.Count; i++)
            if (Matches(settingKeys[i], normalizedQuery))
                return true;
        return false;
    }
}
