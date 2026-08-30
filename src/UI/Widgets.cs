using System;
using System.Globalization;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Settings;
using HowToFish.ModMenu.UI.Logic;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

// setting-bound widgets: each takes a setting, renders it, and mutates it, so features write zero
// gui plumbing. widgets owns ROW layout and every label; controls owns the control rect and its
// pixels. that split is what lets search dimming be a local label colour instead of a parameter on
// every control signature
public sealed class Widgets
{
    // widgets write their setting immediately, so a drag applies live; the cfg write is what
    // defers to mouse release, so a drag costs one disk write instead of one per frame
    private bool _unsaved;
    private readonly ColorPicker _picker = new ColorPicker();

    // normalized query, or empty. set by the renderer before each card so a non-matching row dims
    // while staying usable; never written by a feature
    internal string SearchQuery { get; set; } = string.Empty;
    private Color _labelColor = Theme.TextBody;

    public void MarkDirty() => _unsaved = true;

    public void RenderDeclared(Feature feature)
    {
        var collapsed = false;
        var settings = feature.DeclaredSettings;
        for (var i = 0; i < settings.Count; i++)
        {
            var setting = settings[i];
            if (setting.Kind == SettingKind.Section)
            {
                collapsed = SectionHeader((Setting<bool>)setting, feature, i);
                continue;
            }
            if (collapsed)
                continue;
            // a row that does not match the active query dims but stays usable, so a search never
            // hides the setting next to the one you were looking for
            _labelColor = MenuSearch.Matches(setting.Key, SearchQuery) ? Theme.TextBody : Theme.TextDim;
            // reset in a finally: a row throwing mid-render would otherwise leave every later card
            // in the pass dimmed, which reads as a broken search rather than as a broken feature
            try
            {
                switch (setting.Kind)
                {
                    case SettingKind.Toggle:
                        Toggle((Setting<bool>)setting);
                        break;
                    case SettingKind.Slider:
                        Slider((Setting<float>)setting);
                        break;
                    case SettingKind.Choice:
                        Choice(setting);
                        break;
                    case SettingKind.Color:
                        ColorRow((Setting<Color>)setting);
                        break;
                    case SettingKind.Hotkey:
                        HotkeyRow(setting.Key, (Setting<Bind>)setting);
                        break;
                }
            }
            finally
            {
                _labelColor = Theme.TextBody;
            }
        }
    }

    // returns the collapsed state so the caller can skip everything up to the next marker.
    // force-expanded while a query matches something the section hides, WITHOUT writing the
    // persisted value: a search must not silently rearrange the menu you come back to
    private bool SectionHeader(Setting<bool> setting, Feature feature, int index)
    {
        var persisted = setting.Value;
        var forced = !string.IsNullOrEmpty(SearchQuery) && SectionHoldsAMatch(feature, index);
        var collapsed = persisted && !forced;

        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(Metrics.RowH), GUILayout.ExpandWidth(true));
        var it = Controls.Begin(rect, setting.Description);
        if (Event.current.type == EventType.Repaint)
        {
            if (it.Hover && GUI.enabled)
                Paint.Fill(rect, Theme.CardHover, Metrics.RadiusS);
            var chevron = new Rect(rect.x, rect.center.y - Metrics.IconSize * 0.5f, Metrics.IconSize, Metrics.IconSize);
            Icons.Draw(collapsed ? MenuIcon.ChevronRight : MenuIcon.ChevronDown, chevron, Theme.Primary);
            var hidden = CountHidden(feature, index);
            var caption = collapsed && hidden > 0 ? $"{setting.Key}  ({hidden})" : setting.Key;
            Paint.Text(new Rect(chevron.xMax + Metrics.GapS, rect.y, rect.width, rect.height),
                caption, MenuStyle.Body, Theme.TextBody);
        }
        if (it.Clicked)
        {
            // the click persists the opposite of what is DISPLAYED (collapsed), not of the raw
            // stored value: while force-expanded, collapsed and persisted disagree, and it is the
            // displayed state a click is expected to flip - so clicking a force-expanded section
            // collapses it for after the query is cleared, rather than silently pinning it open
            setting.Value = !collapsed;
            _unsaved = true;
            collapsed = !persisted && !forced;
        }
        return collapsed;
    }

    private static int CountHidden(Feature feature, int markerIndex)
    {
        var count = 0;
        var settings = feature.DeclaredSettings;
        for (var i = markerIndex + 1; i < settings.Count; i++)
        {
            if (settings[i].Kind == SettingKind.Section)
                break;
            count++;
        }
        return count;
    }

    private bool SectionHoldsAMatch(Feature feature, int markerIndex)
    {
        var settings = feature.DeclaredSettings;
        for (var i = markerIndex + 1; i < settings.Count; i++)
        {
            if (settings[i].Kind == SettingKind.Section)
                return false;
            if (MenuSearch.Matches(settings[i].Key, SearchQuery))
                return true;
        }
        return false;
    }

    // ---- rows ----

    // the shared row shape: [label labelw][control flexible][value valuew]. the label is painted
    // here rather than by the control, so dimming is one colour and not a parameter everywhere
    private Rect Row(string label, string tooltip, out Rect value, bool withValue)
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(Metrics.RowH), GUILayout.ExpandWidth(true));
        var labelRect = new Rect(rect.x, rect.y, Mathf.Min(Metrics.LabelW, rect.width * 0.5f), rect.height);
        if (Event.current.type == EventType.Repaint)
            Paint.Text(labelRect, label, MenuStyle.Body, GUI.enabled ? _labelColor : Theme.TextDisabled);
        var valueW = withValue ? Metrics.ValueW : 0f;
        value = new Rect(rect.xMax - valueW, rect.y, valueW, rect.height);
        var control = new Rect(labelRect.xMax + Metrics.GapM, rect.y,
            Mathf.Max(1f, rect.width - labelRect.width - valueW - Metrics.GapM * 2f), rect.height);
        // the invisible tooltip label goes over the WHOLE row, not just the control, so hovering
        // the label surfaces the description too - which is how the built-in rows behaved
        if (!string.IsNullOrEmpty(tooltip))
            GUI.Label(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none);
        return control;
    }

    public void Toggle(Setting<bool> setting)
    {
        var control = Row(setting.Key, setting.Description, out _, false);
        var switchRect = new Rect(control.x, control.y, Metrics.SwitchW, control.height);
        var next = Controls.Switch(switchRect, setting.Value);
        if (next == setting.Value)
            return;
        setting.Value = next;
        _unsaved = true;
    }

    public void Slider(Setting<float> setting)
    {
        var control = Row(setting.Key, setting.Description, out var valueRect, true);
        var live = Finite(setting);
        var next = Controls.Slider(control, live, setting.Min, setting.Max);
        if (Event.current.type == EventType.Repaint)
            // invariant: a comma-decimal locale would otherwise print 1,25 beside a cfg holding 1.25
            Paint.Text(valueRect, next.ToString("0.##", CultureInfo.InvariantCulture),
                MenuStyle.SmallRight, Theme.TextDim);
        if (Mathf.Approximately(next, live))
            return;
        setting.Value = next;
        _unsaved = true;
    }

    // setting<t>.bind passes no acceptablevaluerange, so nothing clamps a hand-edited cfg on load and
    // a float entry can come back NaN or infinite. that value has to be normalized BEFORE the row
    // compares anything: every comparison against a nan is false, so `approximately(next, live)`
    // would miss its early return, while the setter's equalitycomparer<float> says nan equals nan and
    // suppresses the write - leaving the dirty flag set on every repaint and rewriting the whole cfg
    // once per frame, the exact per-frame write the deferred-save model exists to prevent.
    // the normalized value is written back once; it is finite from then on, so this cannot repeat
    private float Finite(Setting<float> setting)
    {
        var live = setting.Value;
        if (!float.IsNaN(live) && !float.IsInfinity(live))
            return live;
        // an infinity still carries a direction, so it clamps to the end it ran off; a nan carries
        // nothing and falls back to the value the setting was declared with
        var normalized = Mathf.Clamp(float.IsNaN(live) ? setting.DefaultValue : live,
            setting.Min, setting.Max);
        setting.Value = normalized;
        _unsaved = true;
        return normalized;
    }

    // non-generic on purpose: renderdeclared dispatches over settingbase, and the enum type varies
    public void Choice(SettingBase setting)
    {
        var control = Row(setting.Key, setting.Description, out _, false);
        var names = Enum.GetNames(setting.ValueType);
        var values = Enum.GetValues(setting.ValueType);
        var current = 0;
        for (var i = 0; i < values.Length; i++)
        {
            if (Equals(values.GetValue(i), setting.BoxedValue))
            {
                current = i;
                break;
            }
        }
        var next = Controls.Segmented(control, current, names, MenuStyle.Small);
        if (next == current)
            return;
        setting.BoxedValue = values.GetValue(next);
        _unsaved = true;
    }

    public void ColorRow(Setting<Color> setting)
    {
        var control = Row(setting.Key, setting.Description, out _, false);
        var live = setting.Value;
        var swatch = new Rect(control.x, control.center.y - Metrics.RowH * 0.3f, Metrics.GapL * 2f, Metrics.RowH * 0.6f);
        var it = Controls.Begin(swatch, setting.Description);
        if (Event.current.type == EventType.Repaint)
        {
            // checkerboard first so a low alpha reads as transparency rather than as a dark colour
            GUI.DrawTexture(swatch, Textures.Checkerboard(16, 4), ScaleMode.ScaleAndCrop);
            Paint.Fill(swatch, live, Metrics.RadiusS);
            Paint.Stroke(swatch, _picker.IsOpen(setting) ? Theme.Primary : Theme.Border, Metrics.Border);
        }
        if (it.Clicked)
            _picker.Toggle(setting, live);

        if (!_picker.IsOpen(setting))
            return;
        var popover = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(_picker.PopoverHeight), GUILayout.ExpandWidth(true));
        var next = live;
        if (_picker.Draw(popover, ref next, MenuStyle.Field, MenuStyle.Small) && next != live)
        {
            setting.Value = next;
            _unsaved = true;
        }
    }

    public void HotkeyRow(string label, Setting<Bind> setting)
    {
        var control = Row(label, setting.Description, out _, false);
        // still capped by the row: a chip wider than the column would overhang the card
        var width = Mathf.Min(ChipWidth(setting), control.width);
        HotkeyChip(new Rect(control.x, control.y, width, control.height), setting);
    }

    // captures the next key or bindable mouse button via inputsystem after click; escape clears it
    public void HotkeyButton(Setting<Bind> setting)
    {
        var width = ChipWidth(setting);
        var rect = GUILayoutUtility.GetRect(width, Metrics.RowH,
            GUILayout.Width(width), GUILayout.Height(Metrics.RowH));
        HotkeyChip(rect, setting);
    }

    // an explicit rect rather than a laid-out one: the card header computes its own columns, so it
    // cannot go through guilayout for this
    public void HotkeyChipAt(Rect rect, Setting<Bind> setting) => HotkeyChip(rect, setting);

    // the label drives the chip's width, so the renderer's card header can size its column the same
    // way the laid-out rows do
    internal static float ChipWidth(Setting<Bind> setting)
        => Controls.HotkeyChipWidth(ChipLabel(setting), MenuStyle.Small);

    private static string ChipLabel(Setting<Bind> setting)
    {
        if (HotkeyCapture.IsCapturing(setting))
            return "press a key";
        var bind = setting.Value;
        return bind.IsBound ? bind.ToString() : "unbound";
    }

    private void HotkeyChip(Rect rect, Setting<Bind> setting)
    {
        var capturing = HotkeyCapture.IsCapturing(setting);
        if (!Controls.HotkeyChip(rect, ChipLabel(setting), capturing, MenuStyle.Small, setting.Description))
            return;
        if (capturing)
            HotkeyCapture.Cancel();
        else
            HotkeyCapture.Begin(setting);
    }

    // ---- plain text and layout helpers ----

    public void Header(string text) => Line(text, MenuStyle.Body, Theme.Primary);
    public void Label(string text) => Line(text, MenuStyle.Body, Theme.TextBody);
    public void Dim(string text) => Line(text, MenuStyle.Small, Theme.TextDim);
    public void Info(string text) => Line(text, MenuStyle.Small, Theme.Info);
    public void Warn(string text) => Line(text, MenuStyle.Small, Theme.Warning);
    public void Error(string text) => Line(text, MenuStyle.Wrapped, Theme.Error);

    private static void Line(string text, GUIStyle style, Color color)
    {
        if (string.IsNullOrEmpty(text))
            return;
        // a wrapped style's height is computed by guilayoututility from the content, exactly as
        // guilayout.label does. measuring it by hand would need the laid-out width, which is not
        // known on the layout event - so the layout and repaint passes would reserve different
        // heights and the whole column would desync
        var rect = style.wordWrap
            ? GUILayoutUtility.GetRect(new GUIContent(text), style, GUILayout.ExpandWidth(true))
            : GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
                GUILayout.Height(Metrics.RowH), GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint)
            Paint.Text(rect, text, style, color);
    }

    public void Space(float amount = 0f) => GUILayout.Space(amount <= 0f ? Metrics.GapM : amount);

    public void Separator()
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(Metrics.GapM), GUILayout.ExpandWidth(true));
        if (Event.current.type != EventType.Repaint)
            return;
        var line = new Rect(rect.x, rect.center.y, rect.width, Metrics.Border);
        Paint.Fill(line, Theme.Separator);
    }

    public string TextField(string name, string value, string placeholder = null)
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(Metrics.RowH), GUILayout.ExpandWidth(true));
        return Controls.TextField(rect, name, value, placeholder, MenuIcon.Search,
            MenuStyle.Field, MenuStyle.Small);
    }

    public bool SelectableRow(string label, bool selected, string tag = null)
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(Metrics.RowH), GUILayout.ExpandWidth(true));
        return Controls.SelectableRow(rect, label, selected, tag, MenuStyle.Body, MenuStyle.SmallRight);
    }

    // brief defect: the real overload takes 3 guistyles (h-scrollbar, v-scrollbar, background) plus
    // options, not 4. a thumb style was never passable here in any case - imgui resolves a scrollbar's
    // thumb as a name lookup for style.name + "thumb" in the active gui.skin, never as an argument -
    // so the thumb is the skin's, which is why menustyle.scrollbar carries the built-in style's name
    public Vector2 BeginList(Vector2 scroll, float height)
        => GUILayout.BeginScrollView(scroll, false, true, GUIStyle.none, MenuStyle.Scrollbar,
            GUIStyle.none, GUILayout.Height(height));

    public void EndList() => GUILayout.EndScrollView();

    public bool Button(string label) => Button(label, ButtonKind.Normal);

    // the reason string renders BESIDE a disabled button, printed as well as tooltipped: a tooltip
    // on a disabled control is not something to rely on, and nothing about why a button is off
    // should require hovering it
    public bool Button(string label, ButtonKind kind, bool enabled = true, string reason = null)
    {
        var rect = GUILayoutUtility.GetRect(new GUIContent(label), MenuStyle.Body,
            GUILayout.Height(Metrics.RowH));
        var saved = GUI.enabled;
        GUI.enabled = saved && enabled;
        var clicked = Controls.Button(rect, label, kind, MenuStyle.Body, reason);
        GUI.enabled = saved;
        return clicked;
    }

    // ---- persistence, unchanged ----

    private const float SaveRetrySeconds = 5f;
    private float _nextAutoRetry;

    // no drag is in flight once hotcontrol is free again, so this is the one write per drag.
    // a text field never reaches here on its own: it holds keyboardcontrol, not hotcontrol, so a
    // setting-writing field would otherwise save once per keystroke - which is why the colour
    // picker's hex field buffers and commits on return or focus loss instead
    public void CommitPendingOnRelease()
    {
        if (!_unsaved)
            return;
        if (Event.current.type != EventType.Repaint || GUIUtility.hotControl != 0)
            return;
        if (Time.unscaledTime < _nextAutoRetry)
            return;
        CommitPendingNow();
        // a failed save keeps the dirty flag; back off so it is not re-attempted per repaint
        if (_unsaved)
            _nextAutoRetry = Time.unscaledTime + SaveRetrySeconds;
    }

    public void CommitPendingNow()
    {
        if (!_unsaved)
            return;
        // stay dirty on a failed save so the change is retried at the next commit point
        if (FeatureManager.SaveConfig())
            _unsaved = false;
    }

    // closing the menu must also close the picker, or a popover survives into the next open with
    // a stale hex buffer
    internal void ClosePicker() => _picker.Close();
}
