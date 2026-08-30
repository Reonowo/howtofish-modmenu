using System.Collections.Generic;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

public readonly struct NineSlice
{
    public readonly Texture2D Texture;
    public readonly RectOffset Border;

    public NineSlice(Texture2D texture, RectOffset border)
    {
        Texture = texture;
        Border = border;
    }
}

// the one deliberate exception to "everything goes through paint". three situations need a real
// texture and nothing else does:
//   1. guistyle backgrounds we cannot paint ourselves - the window ground, the scrollbar trough
//      and thumb, and the feature card (a guilayout group's rect is not known until its children
//      have been laid out, so a painted card ground could only come from a stale rect)
//   2. per-pixel gradients paint cannot express - the picker's sv square, hue strip and alpha strip
//   3. the checkerboard behind the alpha strip, so a low alpha reads as transparency rather than
//      as a dark colour
public static class Textures
{
    private static readonly Dictionary<string, NineSlice> _rounded = new Dictionary<string, NineSlice>();
    private static readonly Dictionary<string, Texture2D> _plain = new Dictionary<string, Texture2D>();
    private static float _svHue = -1f;
    private static Texture2D _sv;

    // size must exceed 2*radius+1 so the nine-slice has a middle row and column to stretch
    public static NineSlice Rounded(Color color, int size, int radius)
    {
        radius = Mathf.Clamp(radius, 0, Mathf.Max(0, (size - 1) / 2));
        var key = $"r|{ColorUtility.ToHtmlStringRGBA(color)}|{size}|{radius}";
        if (_rounded.TryGetValue(key, out var cached) && cached.Texture != null)
            return cached;

        var texture = New(size, size);
        var centre = radius;
        var far = size - 1 - radius;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                // distance to the nearest corner centre; inside the straight edges it is zero
                var dx = x < centre ? centre - x : x > far ? x - far : 0;
                var dy = y < centre ? centre - y : y > far ? y - far : 0;
                var inside = radius == 0 || dx * dx + dy * dy <= radius * radius;
                texture.SetPixel(x, y, inside ? color : Color.clear);
            }
        }
        texture.Apply();
        // the border is the corner block; imgui stretches the middle and leaves the corners intact
        var slice = new NineSlice(texture, new RectOffset(radius + 1, radius + 1, radius + 1, radius + 1));
        _rounded[key] = slice;
        return slice;
    }

    // a rounded rect of `fill` with a `thickness`-pixel `border` ring around it, for guistyle
    // backgrounds that need both. paint.frame does this with two draws; a nine-slice cannot, so
    // the two rings are baked into one texture here
    public static NineSlice RoundedFramed(Color fill, Color border, int size, int radius, int thickness)
    {
        radius = Mathf.Clamp(radius, 0, Mathf.Max(0, (size - 1) / 2));
        thickness = Mathf.Clamp(thickness, 0, Mathf.Max(0, size / 2 - 1));
        var key = $"rf|{ColorUtility.ToHtmlStringRGBA(fill)}|{ColorUtility.ToHtmlStringRGBA(border)}|{size}|{radius}|{thickness}";
        if (_rounded.TryGetValue(key, out var cached) && cached.Texture != null)
            return cached;

        var texture = New(size, size);
        var centre = radius;
        var far = size - 1 - radius;
        var innerRadius = Mathf.Max(0, radius - thickness);
        // the inner rounded rect keeps the SAME corner-arc centres and only shrinks the radius,
        // which is what paint.frame does; offsetting the centres as well collapses the ring at
        // every corner. this deviates from the brief, whose centre+thickness-innerRadius /
        // far-thickness+innerRadius produced a broken border with no arc around any corner
        var innerCentre = centre;
        var innerFar = far;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x < centre ? centre - x : x > far ? x - far : 0;
                var dy = y < centre ? centre - y : y > far ? y - far : 0;
                if (radius > 0 && dx * dx + dy * dy > radius * radius)
                {
                    texture.SetPixel(x, y, Color.clear);
                    continue;
                }
                var inBand = x < centre + thickness || x > far - thickness
                             || y < centre + thickness || y > far - thickness;
                if (!inBand)
                {
                    texture.SetPixel(x, y, fill);
                    continue;
                }
                var ix = x < innerCentre ? innerCentre - x : x > innerFar ? x - innerFar : 0;
                var iy = y < innerCentre ? innerCentre - y : y > innerFar ? y - innerFar : 0;
                var insideFill = x >= thickness && x < size - thickness
                                 && y >= thickness && y < size - thickness
                                 && (innerRadius == 0 || ix * ix + iy * iy <= innerRadius * innerRadius);
                texture.SetPixel(x, y, insideFill ? fill : border);
            }
        }
        texture.Apply();
        var slice = new NineSlice(texture, new RectOffset(radius + 1, radius + 1, radius + 1, radius + 1));
        _rounded[key] = slice;
        return slice;
    }

    public static Texture2D HueStrip(int width, int height)
    {
        var key = $"hue|{width}|{height}";
        if (_plain.TryGetValue(key, out var cached) && cached != null)
            return cached;
        var texture = New(width, height);
        for (var x = 0; x < width; x++)
        {
            var color = Logic.ThemeMath.FromHsv(width <= 1 ? 0f : x / (float)(width - 1), 1f, 1f, 1f);
            for (var y = 0; y < height; y++)
                texture.SetPixel(x, y, color);
        }
        texture.Apply();
        _plain[key] = texture;
        return texture;
    }

    // regenerated only when the hue changes; dragging inside the square does not touch it
    public static Texture2D SaturationValue(float hue, int size)
    {
        if (_sv != null && Mathf.Approximately(_svHue, hue) && _sv.width == size)
            return _sv;
        if (_sv != null && _sv.width != size)
            Object.DestroyImmediate(_sv);
        if (_sv == null || _sv.width != size)
            _sv = New(size, size);
        for (var y = 0; y < size; y++)
        {
            var value = size <= 1 ? 1f : y / (float)(size - 1);
            for (var x = 0; x < size; x++)
            {
                var saturation = size <= 1 ? 0f : x / (float)(size - 1);
                _sv.SetPixel(x, y, Logic.ThemeMath.FromHsv(hue, saturation, value, 1f));
            }
        }
        _sv.Apply();
        _svHue = hue;
        return _sv;
    }

    public static Texture2D Checkerboard(int size, int cell)
    {
        var key = $"check|{size}|{cell}";
        if (_plain.TryGetValue(key, out var cached) && cached != null)
            return cached;
        var light = new Color(0.55f, 0.55f, 0.58f, 1f);
        var dark = new Color(0.35f, 0.35f, 0.38f, 1f);
        var texture = New(size, size);
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
            texture.SetPixel(x, y, (x / cell + y / cell) % 2 == 0 ? light : dark);
        texture.Apply();
        _plain[key] = texture;
        return texture;
    }

    // two pixels, transparent to opaque, tinted per draw - the ramp shape never changes, only the
    // colour behind it does
    public static Texture2D AlphaRamp()
    {
        const string key = "alpha";
        if (_plain.TryGetValue(key, out var cached) && cached != null)
            return cached;
        var texture = New(2, 1);
        texture.SetPixel(0, 0, new Color(1f, 1f, 1f, 0f));
        texture.SetPixel(1, 0, Color.white);
        texture.Apply();
        _plain[key] = texture;
        return texture;
    }

    private static Texture2D New(int width, int height)
        => new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
}
