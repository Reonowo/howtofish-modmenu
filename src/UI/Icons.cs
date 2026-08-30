using HowToFish.ModMenu.Core;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

public enum MenuIcon
{
    None,
    Crosshair,
    Eye,
    Person,
    Spark,
    Gear,
    Search,
    ChevronDown,
    ChevronRight,
    Check,
    Keyboard,
    Grip,
    Warning,
    Tag,
    Clock,
    Fish,
}

// glyphs composed from the paint set only: rounded rect, circle, ring, rotated line. no icon font
// exists for imgui and an atlas would be another asset to ship, so geometry is the whole toolkit.
// chevron is two members rather than one plus a rotation argument, because the rotation IS the
// state and no other icon would ever use such an argument
public static class Icons
{
    public static void Draw(MenuIcon icon, Rect rect, Color color, float thickness = 0f)
    {
        if (icon == MenuIcon.None || Event.current.type != EventType.Repaint)
            return;
        if (thickness <= 0f)
            thickness = Metrics.IconStroke;
        // square the rect and centre it, so a glyph never stretches with its slot
        var side = Mathf.Min(rect.width, rect.height);
        var box = new Rect(rect.x + (rect.width - side) * 0.5f, rect.y + (rect.height - side) * 0.5f, side, side);
        var c = box.center;
        var r = side * 0.5f;

        switch (icon)
        {
            case MenuIcon.Crosshair:
                Paint.Ring(c, r * 0.55f, thickness, color);
                Paint.Line(new Vector2(c.x, box.yMin), new Vector2(c.x, box.yMin + r * 0.3f), color, thickness);
                Paint.Line(new Vector2(c.x, box.yMax - r * 0.3f), new Vector2(c.x, box.yMax), color, thickness);
                Paint.Line(new Vector2(box.xMin, c.y), new Vector2(box.xMin + r * 0.3f, c.y), color, thickness);
                Paint.Line(new Vector2(box.xMax - r * 0.3f, c.y), new Vector2(box.xMax, c.y), color, thickness);
                break;

            case MenuIcon.Eye:
                // a ring plus a filled pupil reads as an eye at 16px; two arcs would not survive
                // the size, and ring is the only hollow round primitive paint offers
                Paint.Ring(c, r * 0.7f, thickness, color);
                Paint.Circle(c, r * 0.28f, color);
                break;

            case MenuIcon.Person:
                Paint.Circle(new Vector2(c.x, box.yMin + r * 0.45f), r * 0.30f, color);
                Paint.Fill(new Rect(c.x - r * 0.52f, c.y + r * 0.15f, r * 1.04f, r * 0.75f), color, r * 0.35f);
                break;

            case MenuIcon.Spark:
                for (var i = 0; i < 4; i++)
                {
                    var angle = i * Mathf.PI / 4f;
                    var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (r * 0.85f);
                    Paint.Line(c - offset, c + offset, color, thickness);
                }
                break;

            case MenuIcon.Gear:
                Paint.Ring(c, r * 0.52f, thickness, color);
                for (var i = 0; i < 6; i++)
                {
                    var saved = GUI.matrix;
                    GUIUtility.RotateAroundPivot(i * 30f, c);
                    Paint.Fill(new Rect(c.x - thickness, box.yMin, thickness * 2f, r * 0.34f), color);
                    GUI.matrix = saved;
                }
                break;

            case MenuIcon.Search:
                Paint.Ring(new Vector2(c.x - r * 0.15f, c.y - r * 0.15f), r * 0.5f, thickness, color);
                Paint.Line(new Vector2(c.x + r * 0.2f, c.y + r * 0.2f), new Vector2(box.xMax - r * 0.1f, box.yMax - r * 0.1f), color, thickness);
                break;

            case MenuIcon.ChevronDown:
                Paint.Line(new Vector2(c.x - r * 0.45f, c.y - r * 0.2f), new Vector2(c.x, c.y + r * 0.25f), color, thickness);
                Paint.Line(new Vector2(c.x, c.y + r * 0.25f), new Vector2(c.x + r * 0.45f, c.y - r * 0.2f), color, thickness);
                break;

            case MenuIcon.ChevronRight:
                Paint.Line(new Vector2(c.x - r * 0.2f, c.y - r * 0.45f), new Vector2(c.x + r * 0.25f, c.y), color, thickness);
                Paint.Line(new Vector2(c.x + r * 0.25f, c.y), new Vector2(c.x - r * 0.2f, c.y + r * 0.45f), color, thickness);
                break;

            case MenuIcon.Check:
                Paint.Line(new Vector2(c.x - r * 0.5f, c.y), new Vector2(c.x - r * 0.12f, c.y + r * 0.4f), color, thickness);
                Paint.Line(new Vector2(c.x - r * 0.12f, c.y + r * 0.4f), new Vector2(c.x + r * 0.52f, c.y - r * 0.42f), color, thickness);
                break;

            case MenuIcon.Keyboard:
                // stroke, not frame: frame's inner fill is an opaque draw, so passing color.clear
                // to it would leave the border colour filling the whole rect rather than hollowing
                // it - a transparent fill draws nothing, it does not erase
                Paint.Stroke(new Rect(box.xMin, c.y - r * 0.42f, side, r * 0.84f), color, thickness);
                for (var i = -1; i <= 1; i++)
                    Paint.Circle(new Vector2(c.x + i * r * 0.36f, c.y), Mathf.Max(1f, thickness * 0.9f), color);
                break;

            case MenuIcon.Grip:
                for (var i = 0; i < 3; i++)
                {
                    var offset = r * (0.25f + i * 0.35f);
                    Paint.Line(new Vector2(box.xMax - offset, box.yMax), new Vector2(box.xMax, box.yMax - offset), color, thickness);
                }
                break;

            case MenuIcon.Warning:
                Paint.Line(new Vector2(c.x, box.yMin), new Vector2(box.xMin, box.yMax), color, thickness);
                Paint.Line(new Vector2(box.xMin, box.yMax), new Vector2(box.xMax, box.yMax), color, thickness);
                Paint.Line(new Vector2(box.xMax, box.yMax), new Vector2(c.x, box.yMin), color, thickness);
                break;

            case MenuIcon.Tag:
                Paint.Stroke(new Rect(box.xMin, c.y - r * 0.45f, side * 0.85f, r * 0.9f), color, thickness);
                Paint.Circle(new Vector2(box.xMin + r * 0.34f, c.y), Mathf.Max(1f, thickness), color);
                break;

            case MenuIcon.Clock:
                Paint.Ring(c, r * 0.72f, thickness, color);
                Paint.Line(c, new Vector2(c.x, c.y - r * 0.45f), color, thickness);
                Paint.Line(c, new Vector2(c.x + r * 0.35f, c.y), color, thickness);
                break;

            case MenuIcon.Fish:
                Paint.Fill(new Rect(box.xMin, c.y - r * 0.34f, side * 0.72f, r * 0.68f), color, r * 0.34f);
                Paint.Line(new Vector2(box.xMax, c.y - r * 0.4f), new Vector2(box.xMax - r * 0.45f, c.y), color, thickness);
                Paint.Line(new Vector2(box.xMax, c.y + r * 0.4f), new Vector2(box.xMax - r * 0.45f, c.y), color, thickness);
                Paint.Line(new Vector2(box.xMax, c.y - r * 0.4f), new Vector2(box.xMax, c.y + r * 0.4f), color, thickness);
                break;
        }
    }

    // a feature with no icon of its own falls back to its tab's, so nothing renders blank
    public static MenuIcon ForTab(Tab tab)
    {
        switch (tab)
        {
            case Tab.Aimbot: return MenuIcon.Crosshair;
            case Tab.Visuals: return MenuIcon.Eye;
            case Tab.Player: return MenuIcon.Person;
            case Tab.Spawn: return MenuIcon.Spark;
            default: return MenuIcon.Gear;
        }
    }
}
