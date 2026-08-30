using UnityEngine;

namespace HowToFish.ModMenu.UI;

public readonly struct Interaction
{
    public readonly int Id;
    public readonly Rect Rect;
    public readonly bool Hover;
    public readonly bool Held;
    public readonly bool Clicked;

    public Interaction(int id, Rect rect, bool hover, bool held, bool clicked)
    {
        Id = id;
        Rect = rect;
        Hover = hover;
        Held = held;
        Clicked = clicked;
    }
}

public enum ButtonKind
{
    Normal,
    Primary,
    Danger,
}

// painted controls. each one takes a rect the caller already reserved through
// guilayoututility.getrect, so guilayout keeps owning stacking, scrolling and content height while
// the pixels are ours
public static class Controls
{
    // ---- focus flag, published once per gui pass; the text field in task 10 is what sets it ----

    private static bool _focusSeenThisPass;

    public static bool AnyTextFieldFocused { get; private set; }

    // called at the top and bottom of the window callback, which is the one place that runs
    // exactly once per imgui event. the update that would observe a keystroke always runs after
    // the pass that observed the focus (modmenuhost: update, then ongui), so a one-event-old flag
    // is the correct answer here rather than merely a tolerable one
    internal static void BeginPass() => _focusSeenThisPass = false;

    internal static void EndPass() => AnyTextFieldFocused = _focusSeenThisPass;

    internal static void NoteTextFieldFocused() => _focusSeenThisPass = true;

    // closing the menu ends the gui pass without running one, so the flag would otherwise stay
    // true forever and permanently mute every hotkey
    public static void ClearFocus()
    {
        _focusSeenThisPass = false;
        AnyTextFieldFocused = false;
        GUIUtility.keyboardControl = 0;
    }

    // ---- the shared interaction shape ----

    // getrect must have run on EVERY event before this, not just repaint, or layout desyncs
    // between passes. two things built-in controls give for free and a painted one does not:
    //   gui.enabled - spawnerfeature disables distance on a client and credit kill on a host purely
    //     by wrapping the calls, and built-ins respect the ambient flag automatically. an inert
    //     interaction here is what keeps that working
    //   gui.tooltip - imgui populates it only from a guicontent carrying one, and paint.text takes
    //     a string, so an invisible guicontent label over the same rect is the only supported way
    //     to feed the footer from a painted control
    public static Interaction Begin(Rect rect, string tooltip = null)
    {
        var id = GUIUtility.GetControlID(FocusType.Passive);
        if (!string.IsNullOrEmpty(tooltip))
            GUI.Label(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none);
        if (!GUI.enabled)
            return new Interaction(id, rect, false, false, false);

        var e = Event.current;
        var hover = rect.Contains(e.mousePosition);
        var held = GUIUtility.hotControl == id;
        var clicked = false;

        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (hover && e.button == 0)
                {
                    GUIUtility.hotControl = id;
                    // a passive control takes no keyboard focus, and runtime imgui never clears it on
                    // its own - so without this a text field keeps focus after you click away, which
                    // mutes every hotkey through anytextfieldfocused and strands the colour picker's
                    // commit-on-focus-loss
                    GUIUtility.keyboardControl = 0;
                    held = true;
                    e.Use();
                }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id)
                {
                    GUIUtility.hotControl = 0;
                    held = false;
                    // fires only if the pointer is still inside, so a drag off the control cancels
                    clicked = hover;
                    e.Use();
                }
                break;
        }
        return new Interaction(id, rect, hover, held, clicked);
    }

    // ---- switch: there is no checkbox in this menu ----

    // feature enable and every settingkind.toggle render as this same pill, so unity's stock
    // light-grey checkbox sprite is deleted rather than restyled
    public static bool Switch(Rect rect, bool value, string tooltip = null)
    {
        var it = Begin(rect, tooltip);
        if (Event.current.type == EventType.Repaint)
        {
            var track = new Rect(rect.x, rect.center.y - Metrics.SwitchH * 0.5f, Metrics.SwitchW, Metrics.SwitchH);
            var knobR = Metrics.SwitchKnob * 0.5f;
            var inset = (Metrics.SwitchH - Metrics.SwitchKnob) * 0.5f;

            Color trackColor;
            Color knobColor;
            if (!GUI.enabled)
            {
                trackColor = Theme.TrackDisabled;
                knobColor = Theme.TextDisabled;
            }
            else if (value)
            {
                trackColor = it.Hover ? Theme.PrimaryHover : Theme.Primary;
                knobColor = Theme.OnPrimary;   // a dark knob on a bright accent
            }
            else
            {
                trackColor = it.Hover ? Theme.BorderStrong : Theme.Track;
                knobColor = Theme.KnobOff;
            }

            Paint.Fill(track, trackColor, Metrics.SwitchH * 0.5f);
            var knobX = value ? track.xMax - inset - knobR : track.x + inset + knobR;
            Paint.Circle(new Vector2(knobX, track.center.y), knobR, knobColor);
        }
        return it.Clicked ? !value : value;
    }

    // ---- button ----

    // the caller's reason string is printed beside a disabled button by widgets, not here: a
    // tooltip on a disabled control is not something to rely on
    public static bool Button(Rect rect, string label, ButtonKind kind, GUIStyle style, string tooltip = null)
    {
        var it = Begin(rect, tooltip);
        if (Event.current.type == EventType.Repaint)
        {
            Color ground;
            var text = Theme.OnPrimary;
            if (!GUI.enabled)
            {
                ground = Theme.CardGround;
                text = Theme.TextDisabled;
            }
            else
            {
                switch (kind)
                {
                    case ButtonKind.Primary:
                        ground = it.Held ? Theme.PrimaryActive : it.Hover ? Theme.PrimaryHover : Theme.Primary;
                        break;
                    case ButtonKind.Danger:
                        ground = it.Held ? Logic.ThemeMath.Shade(Theme.Error, -Theme.ShiftV)
                            : it.Hover ? Logic.ThemeMath.Shade(Theme.Error, Theme.ShiftV) : Theme.Error;
                        break;
                    default:
                        // surface0 -> surface1 -> surface2, which is a ramp step and not an ad-hoc
                        // lighten, so restyling it is an index change
                        ground = it.Held ? Ramp.Surfaces[5] : it.Hover ? Ramp.Surfaces[4] : Ramp.Surfaces[3];
                        text = Theme.TextBody;
                        break;
                }
            }
            Paint.Fill(rect, ground, Metrics.RadiusS);
            Paint.Text(rect, label, style, text);
        }
        return it.Clicked;
    }

    // the fix for "no slider track". today's track is drawn but invisible: panel #1e2129 on a
    // #16181d window, with a thumb tall enough to cover the whole groove. three layers at real
    // contrast instead - surface1 track, accent fill, accent knob ringed in the window ground
    public static float Slider(Rect rect, float value, float min, float max, string tooltip = null)
    {
        // hotcontrol stays claimed across every event of a drag, including layout - where getrect
        // returns a 1x1 dummy and the sample would clamp to an endpoint and get persisted. sample
        // only on the events that actually carry a mouse position, and read rawtype BEFORE begin,
        // whose mousedown branch has already use()d the event by the time the body runs
        var raw = Event.current.rawType;
        var it = Begin(rect, tooltip);
        var knobR = Metrics.SliderKnob * 0.5f;
        // inset by the knob radius so the knob's extremes stay inside the row
        var track = new Rect(rect.x + knobR, rect.center.y - Metrics.SliderTrackH * 0.5f,
            Mathf.Max(1f, rect.width - Metrics.SliderKnob), Metrics.SliderTrackH);

        var next = value;
        if (it.Held && (raw == EventType.MouseDown || raw == EventType.MouseDrag))
        {
            // click anywhere on the row jumps and starts a drag: hotcontrol is claimed on the same
            // mousedown begin used, so the first sample is the click position
            next = Mathf.Lerp(min, max, Mathf.Clamp01((Event.current.mousePosition.x - track.x) / track.width));
            if (Event.current.type == EventType.MouseDrag)
                Event.current.Use();
        }

        if (Event.current.type == EventType.Repaint)
        {
            var span = Mathf.Approximately(max, min) ? 1f : max - min;
            var t = Mathf.Clamp01((next - min) / span);
            var knobX = track.x + track.width * t;
            var radius = Metrics.SliderTrackH * 0.5f;

            if (!GUI.enabled)
            {
                Paint.Fill(track, Theme.TrackDisabled, radius);
                Paint.Circle(new Vector2(knobX, track.center.y), knobR, Theme.TextDisabled);
            }
            else
            {
                Paint.Fill(track, Theme.Track, radius);
                Paint.Fill(new Rect(track.x, track.y, track.width * t, track.height), Theme.Primary, radius);
                var knob = it.Held ? Theme.PrimaryActive : it.Hover ? Theme.PrimaryHover : Theme.Primary;
                // ringed in onprimary so the knob separates from the fill it sits on
                Paint.Circle(new Vector2(knobX, track.center.y), knobR, Theme.OnPrimary);
                Paint.Circle(new Vector2(knobX, track.center.y), Mathf.Max(1f, knobR - Metrics.Border * 1.5f), knob);
            }
        }
        return next;
    }

    // replaces guilayout.toolbar for settingkind.choice. one begin per segment rather than one for
    // the row, so hover and hotcontrol are per-segment and the ambient gui.enabled check still runs
    public static int Segmented(Rect rect, int index, string[] options, GUIStyle style, string tooltip = null)
    {
        if (options == null || options.Length == 0)
            return index;
        if (Event.current.type == EventType.Repaint)
            Paint.Fill(rect, Theme.CardGround, Metrics.RadiusS);

        var next = index;
        var width = rect.width / options.Length;
        for (var i = 0; i < options.Length; i++)
        {
            var cell = new Rect(rect.x + i * width, rect.y, width, rect.height);
            var it = Begin(cell, tooltip);
            if (Event.current.type == EventType.Repaint)
            {
                var selected = i == index;
                if (selected)
                    Paint.Fill(cell, GUI.enabled ? Theme.Primary : Theme.Track, Metrics.RadiusS);
                else if (it.Hover && GUI.enabled)
                    Paint.Fill(cell, Theme.CardHover, Metrics.RadiusS);
                var text = !GUI.enabled ? Theme.TextDisabled : selected ? Theme.OnPrimary : Theme.TextDim;
                Paint.Text(cell, options[i], style, text);
            }
            if (it.Clicked)
                next = i;
        }
        return next;
    }

    // the spawner picker's row. this replaces menustyle.pickerrow and its hand-patched on-state:
    // styleinteractive gave every interactive style the same background in its normal and on
    // states, so a selected row rendered identically to an unselected one
    public static bool SelectableRow(Rect rect, string label, bool selected, string tag,
        GUIStyle style, GUIStyle tagStyle, string tooltip = null)
    {
        var it = Begin(rect, tooltip);
        if (Event.current.type == EventType.Repaint)
        {
            if (selected)
                Paint.Fill(rect, GUI.enabled ? Theme.Primary : Theme.Track, Metrics.RadiusS);
            else if (it.Hover && GUI.enabled)
                Paint.Fill(rect, Theme.CardHover, Metrics.RadiusS);
            // normal is transparent on purpose: a list of dozens of filled rows reads as noise

            var pad = Metrics.GapM;
            var text = !GUI.enabled ? Theme.TextDisabled : selected ? Theme.OnPrimary : Theme.TextBody;
            Paint.Text(new Rect(rect.x + pad, rect.y, rect.width - pad * 2f, rect.height), label, style, text);
            if (!string.IsNullOrEmpty(tag))
                Paint.Text(new Rect(rect.x, rect.y, rect.width - pad, rect.height), tag, tagStyle,
                    selected ? Theme.OnPrimary : Theme.TextDim);
        }
        return it.Clicked;
    }

    // what a caller must reserve for HotkeyChip below: chipminw is a FLOOR, not the width. the icon
    // and its three gaps take 28px of it at scale 1, leaving 92 for the label - narrower than the 96
    // the pre-rework chip was widened away from precisely because "Key.NumpadMultiply" did not fit.
    // measured rather than guessed, because the face is the bundled one and the size scales
    public static float HotkeyChipWidth(string label, GUIStyle style)
    {
        var text = string.IsNullOrEmpty(label) ? 0f : style.CalcSize(new GUIContent(label)).x;
        return Mathf.Max(Metrics.ChipMinW, text + Metrics.IconSize + Metrics.GapS * 3f);
    }

    // returns true on click; the caller decides whether that begins or cancels a capture. the caller
    // reserves hotkeychipwidth above rather than chipminw, so a long bind is never clipped
    public static bool HotkeyChip(Rect rect, string label, bool capturing, GUIStyle style, string tooltip = null)
    {
        var it = Begin(rect, tooltip);
        if (Event.current.type == EventType.Repaint)
        {
            var border = !GUI.enabled ? Theme.Track : capturing ? Theme.Primary : it.Hover ? Theme.BorderStrong : Theme.Border;
            Paint.Frame(rect, Theme.ChipGround, border, Metrics.Border, Metrics.RadiusS);
            var iconBox = new Rect(rect.x + Metrics.GapS, rect.center.y - Metrics.IconSize * 0.5f,
                Metrics.IconSize, Metrics.IconSize);
            var text = !GUI.enabled ? Theme.TextDisabled : capturing ? Theme.Primary : Theme.TextDim;
            Icons.Draw(MenuIcon.Keyboard, iconBox, text);
            var textRect = new Rect(iconBox.xMax + Metrics.GapS, rect.y,
                rect.width - Metrics.IconSize - Metrics.GapS * 3f, rect.height);
            Paint.Text(textRect, label, style, text);
        }
        return it.Clicked;
    }

    // the one control not hand-rolled: caret, selection, ime and clipboard are far too much
    // surface. paint draws the frame, a borderless gui.textfield sits inside it.
    // focus detection is by NAME, not control id: every public gui.textfield overload takes its id
    // internally via getcontrolid(focustype.keyboard, position) and neither accepts nor returns
    // one, so there is no id to compare guiutility.keyboardcontrol against.
    // "name" must be stable and unique per field across the pass - callers use a literal prefix
    // plus the owning setting's key
    public static string TextField(Rect rect, string name, string value, string placeholder,
        MenuIcon icon, GUIStyle style, GUIStyle placeholderStyle)
    {
        // no getcontrolid here: gui.textfield allocates its own id internally and this control
        // reserves none of its own, so adding one would desync the id stream against a pass that
        // took a different branch
        // read before the field draws: on a repaint the focusing mousedown has already been
        // processed in an earlier event of the same frame, so this is current, not stale
        var focused = GUI.GetNameOfFocusedControl() == name;

        if (Event.current.type == EventType.Repaint)
        {
            Paint.Frame(rect, Theme.InputGround, focused ? Theme.Primary : Theme.Border,
                Metrics.Border, Metrics.RadiusS);
        }
        var textX = rect.x + Metrics.GapM;
        if (icon != MenuIcon.None)
        {
            var iconBox = new Rect(rect.x + Metrics.GapS, rect.center.y - Metrics.IconSize * 0.5f,
                Metrics.IconSize, Metrics.IconSize);
            Icons.Draw(icon, iconBox, Theme.TextDim);
            textX = iconBox.xMax + Metrics.GapS;
        }
        var inner = new Rect(textX, rect.y, Mathf.Max(1f, rect.xMax - Metrics.GapM - textX), rect.height);

        GUI.SetNextControlName(name);
        var next = GUI.TextField(inner, value ?? string.Empty, style);

        // re-read AFTER the field: this is the authoritative answer for the flag, because a
        // mousedown inside the field changes focus during that same call
        if (GUI.GetNameOfFocusedControl() == name)
            NoteTextFieldFocused();
        else if (Event.current.type == EventType.Repaint && string.IsNullOrEmpty(next)
                 && !string.IsNullOrEmpty(placeholder))
            Paint.Text(inner, placeholder, placeholderStyle, Theme.Placeholder);

        return next;
    }
}
