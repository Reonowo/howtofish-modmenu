using HowToFish.ModMenu.Core.Settings;
using HowToFish.ModMenu.UI.Logic;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

// an inline popover, not a window: which setting is open is renderer-local state and is never
// persisted. one instance lives on widgets, so only one picker is open at a time
public sealed class ColorPicker
{
    private const int SvResolution = 96;
    private const int HueResolution = 128;

    private SettingBase _open;
    private string _hexBuffer = string.Empty;
    private bool _hadFocus;
    private float _hue;
    private float _saturation;
    private float _value;

    public bool IsOpen(SettingBase setting) => ReferenceEquals(_open, setting);

    public void Toggle(SettingBase setting, Color current)
    {
        if (IsOpen(setting))
        {
            Close();
            return;
        }
        _open = setting;
        _hadFocus = false;
        ThemeMath.ToHsv(current, out _hue, out _saturation, out _value);
        _hexBuffer = ToHex(current);
    }

    public void Close()
    {
        _open = null;
        _hexBuffer = string.Empty;
        _hadFocus = false;
    }

    // sv square + hue strip + alpha strip + hex row, stacked
    public float PopoverHeight => SvResolution * Metrics.Scale + Metrics.RowH * 3f + Metrics.GapM * 4f;

    public bool Draw(Rect rect, ref Color value, GUIStyle textStyle, GUIStyle labelStyle)
    {
        var changed = false;
        // hotcontrol stays claimed across every event of a drag, including layout - where the rect
        // this popover is laid out into is a 1x1 dummy, so a sample taken then would clamp to an
        // edge of the square or strip and be written straight into the setting. sample only on the
        // events that carry a mouse position, and read rawtype BEFORE the begins below, each of
        // which use()s the mousedown it claims
        var raw = Event.current.rawType;
        var dragging = raw == EventType.MouseDown || raw == EventType.MouseDrag;
        var pad = Metrics.GapM;
        var square = new Rect(rect.x + pad, rect.y + pad, SvResolution * Metrics.Scale, SvResolution * Metrics.Scale);
        var hue = new Rect(square.xMax + pad, square.y, Metrics.RowH * 0.7f, square.height);
        var alpha = new Rect(hue.xMax + pad, square.y, Metrics.RowH * 0.7f, square.height);
        var hexRow = new Rect(rect.x + pad, square.yMax + pad, rect.width - pad * 2f, Metrics.RowH);

        if (Event.current.type == EventType.Repaint)
            Paint.Frame(rect, Theme.CardGround, Theme.Border, Metrics.Border, Metrics.RadiusS);

        // ---- sv square: regenerated only when the hue changes ----
        var svIt = Controls.Begin(square);
        if (svIt.Held && dragging)
        {
            _saturation = Mathf.Clamp01((Event.current.mousePosition.x - square.x) / square.width);
            _value = 1f - Mathf.Clamp01((Event.current.mousePosition.y - square.y) / square.height);
            changed = true;
        }
        if (Event.current.type == EventType.Repaint)
        {
            GUI.DrawTexture(square, Textures.SaturationValue(_hue, SvResolution));
            var cursor = new Vector2(square.x + _saturation * square.width,
                square.y + (1f - _value) * square.height);
            Paint.Ring(cursor, Metrics.GapM * 0.6f, Metrics.Border * 1.5f, Theme.TextBody);
        }

        // ---- hue strip: static, generated once ----
        var hueIt = Controls.Begin(hue);
        if (hueIt.Held && dragging)
        {
            _hue = 1f - Mathf.Clamp01((Event.current.mousePosition.y - hue.y) / hue.height);
            changed = true;
        }
        if (Event.current.type == EventType.Repaint)
        {
            // the strip is generated horizontally; a rotated matrix would blur it, so draw it into
            // a rotated rect through the same pivot helper paint.line uses
            var saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(-90f, hue.center);
            var rotated = new Rect(hue.center.x - hue.height * 0.5f, hue.center.y - hue.width * 0.5f,
                hue.height, hue.width);
            GUI.DrawTexture(rotated, Textures.HueStrip(HueResolution, 1));
            GUI.matrix = saved;
            var y = hue.y + (1f - _hue) * hue.height;
            Paint.Line(new Vector2(hue.x, y), new Vector2(hue.xMax, y), Theme.TextBody, Metrics.Border * 2f);
        }

        // ---- alpha strip over a checkerboard, so a low alpha reads as transparency ----
        var alphaIt = Controls.Begin(alpha);
        if (alphaIt.Held && dragging)
        {
            value.a = 1f - Mathf.Clamp01((Event.current.mousePosition.y - alpha.y) / alpha.height);
            changed = true;
        }
        if (Event.current.type == EventType.Repaint)
        {
            GUI.DrawTexture(alpha, Textures.Checkerboard(16, 4), ScaleMode.ScaleAndCrop);
            var opaque = ThemeMath.FromHsv(_hue, _saturation, _value, 1f);
            // a 2x1 ramp tinted per draw: the shape never changes, only the colour behind it
            var saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(-90f, alpha.center);
            var rotated = new Rect(alpha.center.x - alpha.height * 0.5f, alpha.center.y - alpha.width * 0.5f,
                alpha.height, alpha.width);
            GUI.DrawTexture(rotated, Textures.AlphaRamp(), ScaleMode.StretchToFill, true, 0f, opaque, 0f, 0f);
            GUI.matrix = saved;
            var y = alpha.y + (1f - value.a) * alpha.height;
            Paint.Line(new Vector2(alpha.x, y), new Vector2(alpha.xMax, y), Theme.TextBody, Metrics.Border * 2f);
        }

        if (changed)
        {
            var next = ThemeMath.FromHsv(_hue, _saturation, _value, value.a);
            value = next;
            _hexBuffer = ToHex(next);
        }

        // ---- hex field: a renderer-local buffer, committed on return or focus loss ----
        var labelW = Metrics.GapL * 3f;
        Paint.Text(new Rect(hexRow.x, hexRow.y, labelW, hexRow.height), "hex", labelStyle, Theme.TextDim);
        var fieldRect = new Rect(hexRow.x + labelW, hexRow.y, hexRow.width - labelW, hexRow.height);
        var fieldName = "modmenu.hex." + (_open?.Key ?? "none");
        var typed = Controls.TextField(fieldRect, fieldName, _hexBuffer, "RRGGBBAA",
            MenuIcon.None, textStyle, labelStyle);
        if (typed != _hexBuffer)
            _hexBuffer = typed;

        // focus is REMEMBERED across events rather than sampled again before the field draws in the
        // same one: controls.begin now releases keyboardcontrol whenever a painted control claims a
        // press, and the swatch's own begin runs before this method is called at all - so by the
        // time the field is reached the focus is already gone and a within-pass before/after
        // comparison could never see the edge it is looking for
        var focused = GUI.GetNameOfFocusedControl() == fieldName;
        var hadFocus = _hadFocus;
        _hadFocus = focused;

        // the two commit points a text field needs, because it holds keyboardcontrol and never
        // hotcontrol while typing - so the deferred-save model's "commit when hotcontrol frees"
        // would otherwise write the cfg once per character
        var returnPressed = Event.current.type == EventType.KeyDown
                            && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                            && hadFocus;
        var lostFocus = hadFocus && !focused;
        if (returnPressed || lostFocus)
        {
            if (TryParseHex(_hexBuffer, out var parsed))
            {
                value = parsed;
                ThemeMath.ToHsv(parsed, out _hue, out _saturation, out _value);
                changed = true;
            }
            // an unparseable buffer is discarded rather than written; restoring it also tells the
            // user the edit did not take
            _hexBuffer = ToHex(value);
            if (returnPressed)
            {
                Event.current.Use();
                GUIUtility.keyboardControl = 0;
                _hadFocus = false;
            }
        }
        return changed;
    }

    private static string ToHex(Color color) => ColorUtility.ToHtmlStringRGBA(color);

    // accepts 6 or 8 digits, with or without a leading '#'
    private static bool TryParseHex(string text, out Color color)
    {
        color = Color.white;
        if (string.IsNullOrEmpty(text))
            return false;
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("#"))
            trimmed = "#" + trimmed;
        if (trimmed.Length != 7 && trimmed.Length != 9)
            return false;
        return ColorUtility.TryParseHtmlString(trimmed, out color);
    }
}
