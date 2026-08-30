using UnityEngine;

namespace HowToFish.ModMenu.UI;

// world-draw primitives; only valid inside the ongui world pass (repaint events).
// the geometry now goes through paint, so the world pass and the menu share one drawing path.
// the signatures are unchanged on purpose: nametagsfeature and aimbotoverlay call these and this
// rework changes their colours, not their call sites
public static class Draw
{
    public static void Label(Vector2 center, string text, Color color)
    {
        var style = MenuStyle.WorldLabel;
        var content = new GUIContent(text);
        var size = style.CalcSize(content);
        var rect = new Rect(center.x - size.x / 2f, center.y - size.y / 2f, size.x, size.y);
        // shadow pass for readability, unchanged
        Paint.Text(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, style, Color.black);
        Paint.Text(rect, text, style, color);
    }

    public static void Box(Rect rect, Color color, float thickness = 1f)
        => Paint.Stroke(rect, color, thickness);

    public static void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f)
        => Paint.Line(a, b, color, thickness);
}
