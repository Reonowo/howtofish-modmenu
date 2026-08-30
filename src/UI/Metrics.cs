using UnityEngine;

namespace HowToFish.ModMenu.UI;

// every spacing and size in the menu, pre-multiplied by the ui scale. nothing caches a scaled
// value across frames, so a scale change lands on the next one with no invalidation step.
// scaling is numeric and never gui.matrix: a matrix scale resamples the whole gui and blurs text,
// while a dynamic font renders sharp at any fontsize
public static class Metrics
{
    public const float MinScale = 0.75f;
    public const float MaxScale = 1.75f;

    private static float _scale = 1f;

    // clamped on write rather than on read, because setting<float>.bind passes no
    // acceptablevaluerange, so a hand-edited cfg can hold any float at all
    public static float Scale
    {
        get => _scale;
        set => _scale = float.IsNaN(value) ? 1f : Mathf.Clamp(value, MinScale, MaxScale);
    }

    public static float Pad => 10f * _scale;
    public static float GapS => 4f * _scale;
    public static float GapM => 8f * _scale;
    public static float GapL => 14f * _scale;

    public static float RowH => 26f * _scale;
    public static float CardHeaderH => 34f * _scale;
    public static float HeaderH => 40f * _scale;
    public static float FooterH => 28f * _scale;

    public static float SidebarW => 132f * _scale;
    public static float SidebarItemH => 34f * _scale;

    public static float Radius => 6f * _scale;
    public static float RadiusS => 4f * _scale;
    public static float Border => 1f * _scale;

    public static float SwitchW => 38f * _scale;
    public static float SwitchH => 20f * _scale;
    public static float SwitchKnob => 14f * _scale;

    public static float SliderTrackH => 6f * _scale;
    public static float SliderKnob => 14f * _scale;

    public static float LabelW => 140f * _scale;
    public static float ValueW => 48f * _scale;
    public static float ChipMinW => 120f * _scale;
    public static float ScrollW => 10f * _scale;

    public static float GripSize => 16f * _scale;
    public static float AccentBarW => 3f * _scale;
    public static float IconSize => 16f * _scale;
    public static float IconStroke => Mathf.Max(1f, 1.5f * _scale);

    // guistyle.fontsize is an int and most scales make a base size fractional (13 * 0.75 = 9.75),
    // so this is the one metric that rounds. the floor of 8 keeps the smallest text legible at the
    // bottom of the range; every other metric stays float, because imgui rects are float-valued
    public static int FontH1 => FontSize(15);
    public static int FontBody => FontSize(13);
    public static int FontSmall => FontSize(11);

    private static int FontSize(int baseSize) => Mathf.Max(8, Mathf.RoundToInt(baseSize * _scale));

    // the window rect itself is in UNSCALED screen pixels: scale governs the contents, not the
    // frame, so raising the scale in a fixed window shows fewer rows rather than growing it
    public const float DefaultWindowW = 760f;
    public const float DefaultWindowH = 540f;

    // the minimum is the exception, and it has to be. at scale 1.75 the fixed columns alone are
    // sidebarw 231 + labelw 245 + valuew 84 = 560 exactly, so a fixed 560 minimum would leave a
    // slider zero track width before padding, borders or the scrollbar - reproducing the very bug
    // the painted slider exists to fix
    public static float MinWindowWidth => 560f * _scale;
    public static float MinWindowHeight => 360f * _scale;
}
