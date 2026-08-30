using UnityEngine;

namespace HowToFish.ModMenu.UI;

// menu draw primitives. all of it is the gui.drawtexture overload this codebase already calls
// (draw.line and the old colorrow swatch pass 0f, 0f), so rounded corners are gpu-side: no
// generated texture, no nine-slice atlas, no per-colour texture.
// paint takes colours and never chooses them - the theme decides, paint draws
public static class Paint
{
    public static void Fill(Rect rect, Color color, float radius = 0f)
    {
        if (rect.width <= 0f || rect.height <= 0f)
            return;
        // gui.drawtexture's border radius is undefined once it exceeds half the shorter side
        var clamped = Mathf.Max(0f, Mathf.Min(radius, Mathf.Min(rect.width, rect.height) * 0.5f));
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, clamped);
    }

    // square corners on purpose, and no radius parameter: every rounded outline in this menu sits
    // on a known ground and goes through frame below, which is exact. a hollow rounded outline
    // over arbitrary content is not expressible through the tint path above
    public static void Stroke(Rect rect, Color color, float thickness)
    {
        if (thickness <= 0f || rect.width <= 0f || rect.height <= 0f)
            return;
        var t = Mathf.Min(thickness, Mathf.Min(rect.width, rect.height) * 0.5f);
        Fill(new Rect(rect.x, rect.y, rect.width, t), color);
        Fill(new Rect(rect.x, rect.yMax - t, rect.width, t), color);
        Fill(new Rect(rect.x, rect.y + t, t, rect.height - 2f * t), color);
        Fill(new Rect(rect.xMax - t, rect.y + t, t, rect.height - 2f * t), color);
    }

    // border first at full size, then the fill inset by the thickness with the radius reduced to
    // match. two opaque draws instead of one bordered draw, which keeps the whole control on the
    // one gui.drawtexture behaviour this codebase has proven.
    // NOT an outline primitive: a transparent fill draws nothing, it does not erase, so
    // frame(rect, color.clear, c, ...) is a solid block of c. hollow shapes come from stroke or ring
    public static void Frame(Rect rect, Color fill, Color border, float thickness, float radius)
    {
        Fill(rect, border, radius);
        var t = Mathf.Max(0f, thickness);
        var inner = new Rect(rect.x + t, rect.y + t, rect.width - 2f * t, rect.height - 2f * t);
        Fill(inner, fill, Mathf.Max(0f, radius - t));
    }

    // a rounded rect whose radius is half its side IS a circle, so this needs no new mechanism
    public static void Circle(Vector2 centre, float radius, Color color)
        => Fill(new Rect(centre.x - radius, centre.y - radius, radius * 2f, radius * 2f), color, radius);

    // segments rather than a hollow rounded rect, for the same reason stroke has no radius. 24 is
    // enough that a 16px icon ring reads as round; icons are a handful of draws per frame
    private const int RingSegments = 24;

    public static void Ring(Vector2 centre, float radius, float thickness, Color color)
    {
        if (radius <= 0f)
            return;
        var previous = new Vector2(centre.x + radius, centre.y);
        for (var i = 1; i <= RingSegments; i++)
        {
            var angle = i * (2f * Mathf.PI / RingSegments);
            var next = new Vector2(centre.x + Mathf.Cos(angle) * radius, centre.y + Mathf.Sin(angle) * radius);
            Line(previous, next, color, thickness);
            previous = next;
        }
    }

    // the existing rotated-quad line, moved here verbatim from draw.cs
    public static void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f)
    {
        var delta = b - a;
        var length = delta.magnitude;
        if (length < 0.001f)
            return;
        var savedMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, a);
        GUI.DrawTexture(new Rect(a.x, a.y - thickness / 2f, length, thickness),
            Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
        GUI.matrix = savedMatrix;
    }

    // guistyle carries the colour, so it has to be swapped and put back rather than passed. the
    // restore is unconditional because these style objects are shared singletons from menustyle
    public static void Text(Rect rect, string text, GUIStyle style, Color color)
    {
        var saved = style.normal.textColor;
        style.normal.textColor = color;
        try
        {
            GUI.Label(rect, text, style);
        }
        finally
        {
            style.normal.textColor = saved;
        }
    }
}
