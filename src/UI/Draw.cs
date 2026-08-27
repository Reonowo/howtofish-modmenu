using UnityEngine;

namespace HowToFish.ModMenu.UI;

// world-draw primitives; only valid inside the ongui world pass (repaint events)
public static class Draw
{
    public static void Label(Vector2 center, string text, Color color)
    {
        var style = MenuStyle.WorldLabel;
        var content = new GUIContent(text);
        var size = style.CalcSize(content);
        var rect = new Rect(center.x - size.x / 2f, center.y - size.y / 2f, size.x, size.y);
        style.normal.textColor = Color.black;  // shadow pass for readability
        GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), content, style);
        style.normal.textColor = color;
        GUI.Label(rect, content, style);
    }

    public static void Box(Rect rect, Color color, float thickness = 1f)
    {
        Line(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin), color, thickness);
        Line(new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax, rect.yMax), color, thickness);
        Line(new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax), color, thickness);
        Line(new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMin, rect.yMin), color, thickness);
    }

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
}
