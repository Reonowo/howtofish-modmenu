using System;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Settings;
using UnityEngine;

namespace HowToFish.ModMenu.UI;

// setting-bound widgets: each takes a setting, renders it, and mutates it, so features write zero gui plumbing
public sealed class Widgets
{
    // widgets write their setting immediately, so a drag applies live; the cfg write is what
    // defers to mouse release, so a drag costs one disk write instead of one per frame
    private bool _unsaved;

    public void RenderDeclared(Feature feature)
    {
        var collapsed = false;
        foreach (var setting in feature.DeclaredSettings)
        {
            if (setting.Kind == SettingKind.Section)
            {
                collapsed = SectionHeader((Setting<bool>)setting);
                continue;
            }
            if (collapsed)
                continue;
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
    }

    // returns the collapsed state so the caller can skip everything up to the next marker
    private bool SectionHeader(Setting<bool> setting)
    {
        var collapsed = setting.Value;
        var glyph = collapsed ? "▶" : "▼";
        if (GUILayout.Button(new GUIContent($"{glyph} {setting.Key}", setting.Description), MenuStyle.HeaderLabel))
        {
            collapsed = !collapsed;
            setting.Value = collapsed;
            _unsaved = true;
        }
        return collapsed;
    }

    public void Toggle(Setting<bool> setting)
    {
        var next = GUILayout.Toggle(setting.Value, Content(setting));
        if (next != setting.Value)
        {
            setting.Value = next;
            _unsaved = true;
        }
    }

    public void Slider(Setting<float> setting)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(Content(setting), GUILayout.Width(140f));
        var live = setting.Value;
        var next = GUILayout.HorizontalSlider(live, setting.Min, setting.Max);
        GUILayout.Label(next.ToString("0.##"), MenuStyle.DimLabel, GUILayout.Width(48f));
        GUILayout.EndHorizontal();
        if (!Mathf.Approximately(next, live))
        {
            setting.Value = next;
            _unsaved = true;
        }
    }

    // non-generic on purpose: renderdeclared dispatches over settingbase, and the enum type varies
    public void Choice(SettingBase setting)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(Content(setting), GUILayout.Width(140f));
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
        var next = GUILayout.Toolbar(current, names);
        if (next != current)
        {
            setting.BoxedValue = values.GetValue(next);
            _unsaved = true;
        }
        GUILayout.EndHorizontal();
    }

    public void ColorRow(Setting<Color> setting)
    {
        var live = setting.Value;
        GUILayout.BeginHorizontal();
        GUILayout.Label(Content(setting), GUILayout.Width(140f));
        var swatch = GUILayoutUtility.GetRect(24f, 16f, GUILayout.Width(24f));
        GUI.DrawTexture(swatch, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0f, live, 0f, 0f);
        GUILayout.EndHorizontal();
        var next = live;
        next.r = ChannelSlider("r", live.r);
        next.g = ChannelSlider("g", live.g);
        next.b = ChannelSlider("b", live.b);
        next.a = ChannelSlider("a", live.a);
        if (next != live)
        {
            setting.Value = next;
            _unsaved = true;
        }
    }

    public void HotkeyRow(string label, Setting<Bind> setting)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(new GUIContent(label, setting.Description), GUILayout.Width(140f));
        HotkeyButton(setting);
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
    }

    // captures the next key or bindable mouse button via inputsystem after click; escape clears the binding
    public void HotkeyButton(Setting<Bind> setting)
    {
        var capturing = HotkeyCapture.IsCapturing(setting);
        var bind = setting.Value;
        var label = capturing ? "press a key" : bind.IsBound ? bind.ToString() : "unbound";
        // widened from 96: the longest key names ("Key.NumpadMultiply") do not fit a narrower chip
        if (GUILayout.Button(label, MenuStyle.HotkeyChip, GUILayout.Width(150f)))
        {
            if (capturing)
                HotkeyCapture.Cancel();
            else
                HotkeyCapture.Begin(setting);
        }
    }

    public void Header(string text) => GUILayout.Label(text, MenuStyle.HeaderLabel);

    public bool Button(string label) => GUILayout.Button(label);

    private const float SaveRetrySeconds = 5f;
    private float _nextAutoRetry;

    // no drag is in flight once hotcontrol is free again, so this is the one write per drag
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

    private float ChannelSlider(string label, float value)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Space(18f);
        GUILayout.Label(label, MenuStyle.DimLabel, GUILayout.Width(16f));
        var next = GUILayout.HorizontalSlider(value, 0f, 1f);
        GUILayout.EndHorizontal();
        return next;
    }

    private static GUIContent Content(SettingBase setting)
        => new GUIContent(setting.Key, setting.Description);
}
