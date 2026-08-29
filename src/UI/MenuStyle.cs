using UnityEngine;

namespace HowToFish.ModMenu.UI;

// all menu colors in one place
public static class Palette
{
    public static readonly Color Background = Hex("16181d");
    public static readonly Color Panel = Hex("1e2129");
    public static readonly Color PanelLight = Hex("262a34");
    public static readonly Color Accent = Hex("4e8cff");
    public static readonly Color AccentDim = Hex("2f5399");
    public static readonly Color Text = Hex("d6d9e0");
    public static readonly Color TextDim = Hex("8a8f9c");
    public static readonly Color Error = Hex("e05555");

    private static Color Hex(string rgb)
    {
        ColorUtility.TryParseHtmlString("#" + rgb, out var color);
        return color;
    }
}

// programmatic guiskin, flat dark palette; built lazily because cloning gui.skin only works inside ongui
public static class MenuStyle
{
    private static GUISkin _skin;
    private static GUIStyle _worldLabel;

    public static GUIStyle ErrorLabel { get; private set; }
    public static GUIStyle DimLabel { get; private set; }
    public static GUIStyle HeaderLabel { get; private set; }
    public static GUIStyle HotkeyChip { get; private set; }
    public static GUIStyle TabButton { get; private set; }
    public static GUIStyle PickerRow { get; private set; }
    public static GUIStyle FeatureBox { get; private set; }

    public static GUISkin Skin
    {
        get
        {
            if (_skin == null)
                Build();
            return _skin;
        }
    }

    // independent of skin build so the world pass can draw before the menu is ever opened
    public static GUIStyle WorldLabel => _worldLabel ??= new GUIStyle
    {
        alignment = TextAnchor.MiddleCenter,
        fontSize = 12,
        fontStyle = FontStyle.Bold,
    };

    private static void Build()
    {
        _skin = Object.Instantiate(GUI.skin);
        _skin.hideFlags = HideFlags.HideAndDontSave;

        var background = Solid(Palette.Background);
        var panel = Solid(Palette.Panel);
        var panelLight = Solid(Palette.PanelLight);
        var accent = Solid(Palette.Accent);
        var accentDim = Solid(Palette.AccentDim);

        _skin.window.normal.background = background;
        _skin.window.onNormal.background = background;
        _skin.window.normal.textColor = Palette.TextDim;
        _skin.window.onNormal.textColor = Palette.TextDim;
        _skin.window.padding = new RectOffset(10, 10, 24, 10);

        _skin.label.normal.textColor = Palette.Text;
        _skin.label.wordWrap = false;

        StyleInteractive(_skin.button, panel, panelLight, accentDim, Palette.Text);
        StyleInteractive(_skin.toggle, null, null, null, Palette.Text);
        _skin.toggle.onNormal.textColor = Palette.Accent;
        _skin.toggle.onHover.textColor = Palette.Accent;

        _skin.horizontalSlider.normal.background = panel;
        _skin.horizontalSlider.fixedHeight = 14f;
        _skin.horizontalSliderThumb.normal.background = accentDim;
        _skin.horizontalSliderThumb.hover.background = accent;
        _skin.horizontalSliderThumb.active.background = accent;
        _skin.horizontalSliderThumb.fixedWidth = 12f;
        _skin.horizontalSliderThumb.fixedHeight = 14f;

        _skin.box.normal.background = panel;
        _skin.verticalScrollbar.normal.background = panel;
        _skin.verticalScrollbarThumb.normal.background = panelLight;

        ErrorLabel = new GUIStyle(_skin.label)
        {
            wordWrap = true,
        };
        ErrorLabel.normal.textColor = Palette.Error;

        DimLabel = new GUIStyle(_skin.label);
        DimLabel.normal.textColor = Palette.TextDim;

        HeaderLabel = new GUIStyle(_skin.label)
        {
            fontStyle = FontStyle.Bold,
        };
        HeaderLabel.normal.textColor = Palette.Accent;

        HotkeyChip = new GUIStyle(_skin.button)
        {
            fontSize = 10,
            fixedHeight = 18f,
        };

        TabButton = new GUIStyle(_skin.button)
        {
            fixedHeight = 24f,
        };
        TabButton.onNormal.background = accentDim;
        TabButton.onNormal.textColor = Palette.Text;
        TabButton.onHover.background = accent;

        // styleinteractive deliberately gives every interactive style the SAME background in its
        // normal and on states, so a toggle drawn with gui.skin.button renders a selected row
        // identically to an unselected one - no pressed look at all. tabbutton above already had to
        // override that; a list row needs it for the same reason
        PickerRow = new GUIStyle(_skin.button);
        PickerRow.onNormal.background = accentDim;
        PickerRow.onNormal.textColor = Palette.Text;
        PickerRow.onHover.background = accent;

        FeatureBox = new GUIStyle(_skin.box)
        {
            padding = new RectOffset(8, 8, 6, 6),
            margin = new RectOffset(0, 0, 2, 2),
        };
    }

    private static void StyleInteractive(GUIStyle style, Texture2D normal, Texture2D hover, Texture2D active, Color text)
    {
        if (normal != null)
        {
            style.normal.background = normal;
            style.onNormal.background = normal;
        }
        if (hover != null)
        {
            style.hover.background = hover;
            style.onHover.background = hover;
        }
        if (active != null)
        {
            style.active.background = active;
            style.onActive.background = active;
        }
        style.normal.textColor = text;
        style.hover.textColor = text;
        style.active.textColor = text;
    }

    private static Texture2D Solid(Color color)
    {
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixel(0, 0, color);
        texture.Apply();
        return texture;
    }
}
