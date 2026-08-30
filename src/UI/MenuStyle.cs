using UnityEngine;

namespace HowToFish.ModMenu.UI;

// themed styles; built lazily because font resolution and texture generation only work inside ongui
public static class MenuStyle
{
    private static GUIStyle _worldLabel;

    // independent of every other style so the world pass can draw before the menu is ever opened.
    // fontsize is NOT scaled: the world pass is game-space annotation, and the ui scale governs the
    // menu's contents only
    public static GUIStyle WorldLabel
    {
        get
        {
            _worldLabel ??= new GUIStyle
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12,
                fontStyle = FontStyle.Bold,
            };
            _worldLabel.font = Fonts.UI;
            return _worldLabel;
        }
    }

    private static GUIStyle _h1, _body, _small, _smallRight, _wrapped, _field;
    private static GUIStyle _scrollbar, _window, _card, _cardFaulted;

    // every getter re-applies font and fontsize rather than caching them, which is what makes a
    // ui scale change take effect on the next frame with no invalidation step
    public static GUIStyle H1 => Text(ref _h1, Metrics.FontH1, FontStyle.Bold, TextAnchor.MiddleLeft, false);
    public static GUIStyle Body => Text(ref _body, Metrics.FontBody, FontStyle.Normal, TextAnchor.MiddleLeft, false);
    public static GUIStyle Small => Text(ref _small, Metrics.FontSmall, FontStyle.Normal, TextAnchor.MiddleLeft, false);
    public static GUIStyle SmallRight => Text(ref _smallRight, Metrics.FontSmall, FontStyle.Normal, TextAnchor.MiddleRight, false);
    public static GUIStyle Wrapped => Text(ref _wrapped, Metrics.FontSmall, FontStyle.Normal, TextAnchor.UpperLeft, true);

    private static GUIStyle Text(ref GUIStyle style, int size, FontStyle weight, TextAnchor anchor, bool wrap)
    {
        style ??= new GUIStyle { padding = new RectOffset(0, 0, 0, 0), clipping = TextClipping.Clip };
        style.font = Fonts.UI;   // null is legitimate: imgui then uses its built-in face
        style.fontSize = size;
        style.fontStyle = weight;
        style.alignment = anchor;
        style.wordWrap = wrap;
        style.normal.textColor = Theme.TextBody;
        return style;
    }

    // borderless: paint draws the frame, this only carries the caret, selection and font
    public static GUIStyle Field
    {
        get
        {
            _field ??= new GUIStyle
            {
                padding = new RectOffset(0, 0, 0, 0),
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
            };
            _field.font = Fonts.UI;
            _field.fontSize = Metrics.FontBody;
            _field.normal.textColor = Theme.TextBody;
            _field.focused.textColor = Theme.TextBody;
            _field.hover.textColor = Theme.TextBody;
            _field.active.textColor = Theme.TextBody;
            return _field;
        }
    }

    // unity's scroll view owns thumb sizing, drag and click-page, and re-implementing that is more
    // risk than one generated texture - so this is the second of the three legitimate texture cases.
    // named on purpose: gui.verticalscrollbar resolves its thumb and buttons as a skin lookup for
    // style.name + "thumb"/"upbutton"/"downbutton", so an unnamed style makes three failed lookups
    // per event, each logging a warning and returning the error style. constructing from the
    // built-in style's name is what keeps those three lookups resolving - the trough is then
    // re-skinned over it, and the thumb stays the skin's own
    public static GUIStyle Scrollbar
    {
        get
        {
            _scrollbar ??= new GUIStyle("verticalscrollbar") { margin = new RectOffset(0, 0, 0, 0) };
            Slice(_scrollbar, Theme.ScrollTrough);
            _scrollbar.fixedWidth = Metrics.ScrollW;
            return _scrollbar;
        }
    }

    // rounded window corners with transparency outside the radius; no padding and no title text,
    // because the header chrome is drawn by the renderer
    public static GUIStyle Window
    {
        get
        {
            _window ??= new GUIStyle { padding = new RectOffset(0, 0, 0, 0) };
            Slice(_window, Theme.WindowGround, Metrics.Radius);
            // imgui draws a focused window from onnormal, so both states need the same ground
            _window.onNormal.background = _window.normal.background;
            return _window;
        }
    }

    // the third texture case, and correction 3 in the plan: a guilayout group's rect is not known
    // until its children have been laid out, so a painted card ground could only ever come from
    // the previous pass's rect. begineverticals background is drawn on repaint from the layout
    // pass's rect, which is exactly the problem it exists to solve
    public static GUIStyle Card(bool faulted)
    {
        var slot = faulted ? _cardFaulted : _card;
        if (slot == null)
        {
            slot = new GUIStyle();
            if (faulted)
                _cardFaulted = slot;
            else
                _card = slot;
        }
        var pad = Mathf.RoundToInt(Metrics.GapM);
        slot.padding = new RectOffset(pad, pad, pad, pad);
        slot.margin = new RectOffset(0, 0, Mathf.RoundToInt(Metrics.GapS), Mathf.RoundToInt(Metrics.GapS));
        SliceFramed(slot, Theme.CardGround, faulted ? Theme.Error : Theme.Border, Metrics.Radius, Metrics.Border);
        return slot;
    }

    private static void Slice(GUIStyle style, Color color, float radius = 0f)
    {
        var size = Mathf.Max(4, Mathf.RoundToInt(radius) * 2 + 3);
        var slice = Textures.Rounded(color, size, Mathf.RoundToInt(radius));
        style.normal.background = slice.Texture;
        style.border = slice.Border;
    }

    // a bordered nine-slice: the border colour fills the outer texture and the ground is drawn
    // inset, which is the same two-pass shape paint.frame uses
    private static void SliceFramed(GUIStyle style, Color fill, Color border, float radius, float thickness)
    {
        var r = Mathf.RoundToInt(radius);
        var size = Mathf.Max(6, r * 2 + 3);
        var t = Mathf.Max(1, Mathf.RoundToInt(thickness));
        var key = Textures.RoundedFramed(fill, border, size, r, t);
        style.normal.background = key.Texture;
        style.onNormal.background = key.Texture;
        style.border = key.Border;
    }
}
