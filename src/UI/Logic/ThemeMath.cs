using UnityEngine;

namespace HowToFish.ModMenu.UI.Logic;

// pure colour and ramp arithmetic. hsv is hand-rolled rather than color.rgbtohsv because that
// member is native-backed and unprobed outside a unity player, and the probed native set throws
// securityexception in a plain test host - the same reason aimmath exists
public static class ThemeMath
{
    // hover and active are a step along a ramp, never an ad-hoc lighten, so restyling a control is
    // an index change. clamps rather than wraps: wrapping would make the darkest surface's "hover"
    // the lightest one
    public static int Step(int index, int delta, int count)
    {
        if (count <= 0)
            return 0;
        var stepped = index + delta;
        if (stepped < 0)
            return 0;
        return stepped >= count ? count - 1 : stepped;
    }

    public static void ToHsv(Color color, out float h, out float s, out float v)
    {
        var max = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        var min = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
        var chroma = max - min;
        v = max;
        s = max <= 0f ? 0f : chroma / max;
        if (chroma <= 0f)
        {
            // grey has no hue; reporting 0 keeps fromhsv a true inverse for it
            h = 0f;
            return;
        }
        float sector;
        if (max == color.r)
            sector = (color.g - color.b) / chroma;
        else if (max == color.g)
            sector = 2f + (color.b - color.r) / chroma;
        else
            sector = 4f + (color.r - color.g) / chroma;
        sector /= 6f;
        h = sector < 0f ? sector + 1f : sector;
    }

    public static Color FromHsv(float h, float s, float v, float a)
    {
        // subtracting floor wraps into [0,1) without mathf.repeat, whose epsilon handling at
        // exactly 1.0 is not something this needs to depend on
        h -= Mathf.Floor(h);
        s = Mathf.Clamp01(s);
        v = Mathf.Clamp01(v);
        var scaled = h * 6f;
        var sector = (int)scaled;      // h < 1 guarantees 0..5, so the default arm is sector 5
        var fraction = scaled - sector;
        var p = v * (1f - s);
        var q = v * (1f - s * fraction);
        var t = v * (1f - s * (1f - fraction));
        switch (sector)
        {
            case 0: return new Color(v, t, p, a);
            case 1: return new Color(q, v, p, a);
            case 2: return new Color(p, v, t, a);
            case 3: return new Color(p, q, v, a);
            case 4: return new Color(t, p, v, a);
            default: return new Color(v, p, q, a);
        }
    }

    // the accent is a single hex with no ramp behind it, so its interactive states come from a
    // value shift. clamp01 inside fromhsv is what stops a bright accent rolling over
    public static Color Shade(Color color, float deltaV)
    {
        ToHsv(color, out var h, out var s, out var v);
        return FromHsv(h, s, v + deltaV, color.a);
    }
}
