using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Settings;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HowToFish.ModMenu.UI;

public static class MenuRenderer
{
    private const int WindowId = 0x4866;
    private const float WindowWidth = 560f;
    private const float WindowHeight = 420f;

    private static readonly Tab[] TabValues = (Tab[])Enum.GetValues(typeof(Tab));

    private static Setting<Bind> _toggleKey;
    private static Setting<Vector2> _windowPos;
    private static Rect _windowRect = new Rect(120f, 120f, WindowWidth, WindowHeight);
    private static bool _positionDirty;
    private static Tab _activeTab;
    private static readonly Dictionary<Tab, Vector2> _scroll = new Dictionary<Tab, Vector2>();
    internal static Widgets _widgets;

    public static bool IsOpen { get; private set; }

    public static void Init(ConfigFile config)
    {
        _toggleKey = new Setting<Bind>("ToggleKey", Bind.FromKey(Key.Insert), "opens and closes the mod menu", SettingKind.Hotkey);
        _windowPos = new Setting<Vector2>("WindowPos", new Vector2(120f, 120f), "persisted menu window position", SettingKind.None);
        _toggleKey.Bind(config, "Menu");
        _windowPos.Bind(config, "Menu");
        _windowRect.position = _windowPos.Value;
        ClampToScreen();  // a resolution change can never strand the window off-screen
        _widgets = new Widgets();
    }

    public static void CheckToggle()
    {
        if (HotkeyCapture.SuppressThisFrame)
            return;
        if (_toggleKey == null || !KeyPoll.WasPressed(_toggleKey.Value))
            return;
        SetOpen(!IsOpen);
    }

    public static void SetOpen(bool open)
    {
        if (IsOpen == open)
            return;
        IsOpen = open;
        if (open)
        {
            ClampToScreen();
        }
        else
        {
            HotkeyCapture.Cancel();
            _widgets.CommitPendingNow();
            CommitWindowPos();
            FeatureManager.RetryPendingSave();
        }
        InputBlocker.OnMenuToggled(open);
    }

    // runs on every imgui event: gating controls to repaint would break layout/input handling
    public static void OnGUI()
    {
        if (!IsOpen)
            return;
        var savedSkin = GUI.skin;
        GUI.skin = MenuStyle.Skin;
        var next = GUI.Window(WindowId, _windowRect, DrawWindow, "howtofish mod menu");
        GUI.skin = savedSkin;
        if (next.position != _windowRect.position)
            _positionDirty = true;
        _windowRect = next;
        // committing on mouse-up (not per drag frame) keeps bepinex from writing the cfg every frame
        if (_positionDirty && Event.current.rawType == EventType.MouseUp)
            CommitWindowPos();
    }

    public static void Shutdown()
    {
        _widgets?.CommitPendingNow();
        CommitWindowPos();
        FeatureManager.RetryPendingSave();
    }

    private static void DrawWindow(int id)
    {
        GUI.skin = MenuStyle.Skin;  // window callbacks do not reliably inherit the caller's skin
        EnsureActiveTabValid();
        DrawTabBar();
        DrawActiveTab();
        DrawFooter();
        _widgets.CommitPendingOnRelease();  // outside the rows so a mid-drag disable still commits
        GUI.DragWindow(new Rect(0f, 0f, 10000f, 20f));
    }

    private static void EnsureActiveTabValid()
    {
        if (TabHasEntries(_activeTab))
            return;
        foreach (var tab in TabValues)
        {
            if (TabHasEntries(tab))
            {
                _activeTab = tab;
                return;
            }
        }
    }

    private static void DrawTabBar()
    {
        GUILayout.BeginHorizontal();
        foreach (var tab in TabValues)
        {
            // a tab renders only if at least one feature registered under it
            if (!TabHasEntries(tab))
                continue;
            var isActive = tab == _activeTab;
            if (GUILayout.Toggle(isActive, tab.ToString(), MenuStyle.TabButton) && !isActive)
                _activeTab = tab;
        }
        GUILayout.EndHorizontal();
    }

    private static bool TabHasEntries(Tab tab)
    {
        foreach (var entry in FeatureManager.Entries)
            if (entry.Tab == tab)
                return true;
        return false;
    }

    private static void DrawActiveTab()
    {
        _scroll.TryGetValue(_activeTab, out var scroll);
        scroll = GUILayout.BeginScrollView(scroll);
        _scroll[_activeTab] = scroll;
        foreach (var entry in FeatureManager.Entries)
            if (entry.Tab == _activeTab)
                DrawFeatureRow(entry);
        GUILayout.EndScrollView();
    }

    private static void DrawFeatureRow(FeatureEntry entry)
    {
        GUILayout.BeginVertical(MenuStyle.FeatureBox);
        GUILayout.BeginHorizontal();
        if (entry.Fault != null)
        {
            // faulted features stay listed but greyed out with their error
            GUI.enabled = false;
            GUILayout.Toggle(false, entry.Name);
            GUI.enabled = true;
        }
        else
        {
            var feature = entry.Feature;
            var next = GUILayout.Toggle(feature.IsEnabled, new GUIContent(feature.Name, feature.Description));
            if (next != feature.IsEnabled)
                FeatureManager.SetEnabled(feature, next);
            GUILayout.FlexibleSpace();
            _widgets.HotkeyButton(feature.Hotkey);
        }
        GUILayout.EndHorizontal();
        if (entry.Fault != null)
        {
            GUILayout.Label(entry.Fault, MenuStyle.ErrorLabel);
        }
        else if (entry.Feature.IsEnabled)
        {
            // settings block indented beneath while enabled; disabled features collapse
            GUILayout.BeginHorizontal();
            GUILayout.Space(18f);
            GUILayout.BeginVertical();
            FeatureManager.InvokeOnMenu(entry, _widgets);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();
    }

    private static void DrawFooter()
    {
        GUILayout.FlexibleSpace();
        // menu-wide, not spawner-local: the shared harmony prefixes are what keep return and '.'
        // out of the game while a text field has focus, and nothing else in the ui would ever show
        // that they failed to apply - a holder has no feature row to grey out
        var sharedFault = FeatureManager.SharedPatchFault;
        if (sharedFault != null)
            GUILayout.Label($"key interception inactive ({sharedFault}) - Return may open the game's chat and '.' may toggle decals while typing",
                MenuStyle.ErrorLabel);
        GUILayout.BeginHorizontal();
        GUILayout.Label("menu key", MenuStyle.DimLabel, GUILayout.Width(60f));
        _widgets.HotkeyButton(_toggleKey);
        GUILayout.Label(GUI.tooltip ?? string.Empty, MenuStyle.DimLabel);  // description tooltips surface here
        GUILayout.EndHorizontal();
    }

    private static void CommitWindowPos()
    {
        if (!_positionDirty || _windowPos == null || !_windowPos.IsBound)
            return;
        _windowPos.Value = _windowRect.position;
        // auto-save is off, so the moved window reaches disk only through this explicit save;
        // stay dirty on failure so the position is retried at the next commit point
        if (FeatureManager.SaveConfig())
            _positionDirty = false;
    }

    private static void ClampToScreen()
    {
        _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
        _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));
    }
}
