using HowToFish.ModMenu.UI.Logic;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

// the palette's own two ordered ramps. stepping is index arithmetic, so restyling a control is a
// one-line index change and no palette step is unreachable - which is the whole reason the
// seven-tier priority abstraction from themeprovider was rejected: mocha ships twelve monochrome
// steps and seven tiers can only ever reach seven of them
public static class Ramp
{
    public static readonly Color[] Surfaces =
    {
        Mocha.Crust, Mocha.Mantle, Mocha.Base, Mocha.Surface0, Mocha.Surface1, Mocha.Surface2,
    };

    public static readonly Color[] Inks =
    {
        Mocha.Overlay0, Mocha.Overlay1, Mocha.Overlay2, Mocha.Subtext0, Mocha.Subtext1, Mocha.Text,
    };

    public static Color Surface(int index, int delta = 0)
        => Surfaces[ThemeMath.Step(index, delta, Surfaces.Length)];

    public static Color Ink(int index, int delta = 0)
        => Inks[ThemeMath.Step(index, delta, Inks.Length)];
}
