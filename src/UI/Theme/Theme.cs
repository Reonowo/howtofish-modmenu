using HowToFish.ModMenu.UI.Logic;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

// red is deliberately absent: it is the error role, and offering it as an accent would make an
// enabled switch indistinguishable from a fault. the other four collisions (mauve/debug,
// green/success, peach/warning, sapphire/info) are accepted, because nothing in the menu signals
// state by colour alone - a faulted card carries a warning triangle and its message, a disabled
// button prints its reason, and the overlay is a labelled instrument
public enum Accent
{
    Blue,
    Mauve,
    Pink,
    Green,
    Peach,
    Teal,
    Sapphire,
    Lavender,
}

// semantic roles resolved to ramp indices. every control names a role or the ramp index behind
// one; no control names a hex.
// this type holds the one piece of mutable static state in the theme, so it lives outside the
// ui.logic quarantine by the letter of the rule as well as by the colorutility reason in mocha.cs
public static class Theme
{
    // accent hover and active are a value shift rather than a ramp step, because an accent is a
    // single hex with no ramp behind it. 0.07 is what themeprovider uses for interactive states
    public const float ShiftV = 0.07f;

    public static Accent ActiveAccent { get; private set; } = Accent.Blue;
    public static Color Primary { get; private set; } = Mocha.Blue;

    // exactly one initializer (menurenderer.init, immediately after binding) and one writer (the
    // accent control in the menu pane). the framework supplies neither: featuremanager's
    // settingchanged handler returns early for any key but "Enabled" and its configreloaded
    // handler syncs only enabled state, so a hand edit to Accent picked up by a config reload does
    // not apply until the next launch - the same behaviour windowpos already has
    public static void SetAccent(Accent accent)
    {
        ActiveAccent = accent;
        Primary = ColorOf(accent);
    }

    public static Color ColorOf(Accent accent)
    {
        switch (accent)
        {
            case Accent.Mauve: return Mocha.Mauve;
            case Accent.Pink: return Mocha.Pink;
            case Accent.Green: return Mocha.Green;
            case Accent.Peach: return Mocha.Peach;
            case Accent.Teal: return Mocha.Teal;
            case Accent.Sapphire: return Mocha.Sapphire;
            case Accent.Lavender: return Mocha.Lavender;
            default: return Mocha.Blue;
        }
    }

    public static Color PrimaryHover => ThemeMath.Shade(Primary, ShiftV);
    public static Color PrimaryActive => ThemeMath.Shade(Primary, -ShiftV);

    // surfaces, darkest first
    public static Color WindowGround => Ramp.Surfaces[0];   // crust
    public static Color TitleBar => Ramp.Surfaces[0];
    public static Color ScrollTrough => Ramp.Surfaces[0];
    public static Color SidebarGround => Ramp.Surfaces[1];  // mantle
    public static Color ContentGround => Ramp.Surfaces[2];  // base
    public static Color CardGround => Ramp.Surfaces[3];     // surface0
    public static Color ChipGround => Ramp.Surfaces[3];
    public static Color InputGround => Ramp.Surfaces[3];
    public static Color TrackDisabled => Ramp.Surfaces[3];
    public static Color CardHover => Ramp.Surfaces[4];      // surface1
    public static Color Border => Ramp.Surfaces[4];
    public static Color Separator => Ramp.Surfaces[4];
    public static Color Track => Ramp.Surfaces[4];
    public static Color ScrollGrab => Ramp.Surfaces[4];
    public static Color BorderStrong => Ramp.Surfaces[5];   // surface2
    public static Color ScrollGrabHover => Ramp.Surfaces[5];

    // inks
    public static Color TextDisabled => Ramp.Inks[0];       // overlay0
    public static Color TextDim => Ramp.Inks[2];            // overlay2
    public static Color Placeholder => Ramp.Inks[2];
    public static Color TextBody => Ramp.Inks[5];           // text

    // status
    public static Color Error => Mocha.Red;
    public static Color Warning => Mocha.Peach;
    public static Color Success => Mocha.Green;
    public static Color Info => Mocha.Sapphire;
    public static Color Debug => Mocha.Mauve;

    // text or a knob sitting on an accent fill, and the switch knob while off
    public static Color OnPrimary => Ramp.Surfaces[2];      // base
    public static Color KnobOff => Ramp.Inks[3];            // subtext0
}
