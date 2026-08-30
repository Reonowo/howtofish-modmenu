using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Settings;
using HowToFish.ModMenu.UI.Logic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HowToFish.ModMenu.UI;

public static class MenuRenderer
{
    private const int WindowId = 0x4866;

    private static readonly Tab[] TabValues = (Tab[])Enum.GetValues(typeof(Tab));

    private static Setting<Bind> _toggleKey;
    private static Setting<Vector2> _windowPos;
    private static Setting<Vector2> _windowSize;
    private static Setting<float> _uiScale;
    private static Setting<Accent> _accent;
    private static Rect _windowRect = new Rect(120f, 120f, Metrics.DefaultWindowW, Metrics.DefaultWindowH);
    private static bool _rectDirty;
    private static Vector2? _pendingSize;
    private static Tab _activeTab;
    private static bool _menuPane;   // the gear item's pane, which is not a Tab
    // transient ui state, deliberately not a setting: a restart should not restore a half-typed
    // query. the normalized form is recomputed once per pass rather than once per card
    private static string _search = string.Empty;
    private static string _query = string.Empty;
    private static readonly Dictionary<Tab, Vector2> _scroll = new Dictionary<Tab, Vector2>();
    internal static Widgets _widgets;

    private static Rect _headerRect, _sidebarRect, _contentRect, _footerRect;

    public static bool IsOpen { get; private set; }

    public static void Init(ConfigFile config)
    {
        _toggleKey = new Setting<Bind>("ToggleKey", Bind.FromKey(Key.Insert), "opens and closes the mod menu", SettingKind.Hotkey);
        _windowPos = new Setting<Vector2>("WindowPos", new Vector2(120f, 120f), "persisted menu window position", SettingKind.None);
        _windowSize = new Setting<Vector2>("WindowSize", new Vector2(Metrics.DefaultWindowW, Metrics.DefaultWindowH),
            "persisted menu window size", SettingKind.None);
        _uiScale = new Setting<float>("UIScale", 1f, "menu text and control size", SettingKind.Slider)
        {
            Min = Metrics.MinScale,
            Max = Metrics.MaxScale,
        };
        _accent = new Setting<Accent>("Accent", Accent.Blue, "menu accent colour", SettingKind.Choice);
        _toggleKey.Bind(config, "Menu");
        _windowPos.Bind(config, "Menu");
        _windowSize.Bind(config, "Menu");
        _uiScale.Bind(config, "Menu");
        _accent.Bind(config, "Menu");

        // the one initializer for each of the two statics that mirror a setting. the framework
        // supplies neither: onsettingchanged returns early for any key but "Enabled" and
        // onconfigreloaded syncs only enabled state, so a hand edit picked up by a config reload
        // does not apply until the next launch - stated here rather than discovered.
        // metrics.scale clamps on write, which matters because setting<t>.bind passes no
        // acceptablevaluerange, so the cfg can hold any float at all
        Metrics.Scale = _uiScale.Value;
        Theme.SetAccent(_accent.Value);

        _windowRect = new Rect(_windowPos.Value, _windowSize.Value);
        ClampToScreen();  // a resolution change can never strand or oversize the window
        _widgets = new Widgets();
    }

    public static void CheckToggle()
    {
        if (HotkeyCapture.SuppressThisFrame)
            return;
        // a bound letter typed into a menu text field must not close the menu mid-word. the flag is
        // written by the previous gui pass, which is correct rather than merely tolerable:
        // modmenuhost runs update (this) before ongui, so the pass that observed the focus always
        // precedes the update that would observe the keystroke
        if (Controls.AnyTextFieldFocused)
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
            // closing ends the gui pass without running one, so the focus flag would otherwise
            // stay set and mute every hotkey for the rest of the session
            Controls.ClearFocus();
            HotkeyCapture.Cancel();
            _widgets.CommitPendingNow();
            _widgets.ClosePicker();
            CommitWindowRect();
            FeatureManager.RetryPendingSave();
        }
        InputBlocker.OnMenuToggled(open);
    }

    // runs on every imgui event: gating controls to repaint would break layout/input handling
    public static void OnGUI()
    {
        if (!IsOpen)
            return;
        // the grip writes here rather than to _windowrect directly, so the gui.window return-value
        // round-trip stays the single writer. that is clarity, not correctness: the callback is
        // deferred and runs after this method returns, so a callback-side write would survive and
        // apply one event late either way
        if (_pendingSize.HasValue)
        {
            _windowRect.size = _pendingSize.Value;
            _pendingSize = null;
            _rectDirty = true;
        }
        // only the MINIMUM is enforced per event: that is what grows the window when the ui scale rises
        // past what it can hold. clamping to the screen edge here too would permanently shrink a window
        // dragged past the right edge, and the drag's own dirty flag would commit that to the cfg. the
        // screen maximum belongs to the grip drag and to clamptoscreen
        _windowRect.width = Mathf.Max(_windowRect.width, Metrics.MinWindowWidth);
        _windowRect.height = Mathf.Max(_windowRect.height, Metrics.MinWindowHeight);
        // no skin swap: every control paints its own pixels and passes its own guistyle, so the
        // ambient skin is never consulted. the old save/restore existed only because the menu was
        // drawn out of a cloned gui.skin
        var next = GUI.Window(WindowId, _windowRect, DrawWindow, GUIContent.none, MenuStyle.Window);
        if (next != _windowRect)
            _rectDirty = true;
        _windowRect = next;
        // committing on mouse-up (not per drag frame) keeps bepinex from writing the cfg every frame
        if (_rectDirty && Event.current.rawType == EventType.MouseUp)
            CommitWindowRect();
    }

    public static void Shutdown()
    {
        _widgets?.CommitPendingNow();
        CommitWindowRect();
        FeatureManager.RetryPendingSave();
    }

    private static void DrawWindow(int id)
    {
        Controls.BeginPass();
        try
        {
            EnsureActiveTabValid();
            LayoutShell();
            DrawHeader();
            DrawSidebar();
            DrawContent();
            DrawFooter();
            DrawGrip();
        }
        finally
        {
            // the pass is what publishes the text-field focus flag, and the commit is what turns a
            // released drag into one disk write; neither may be skipped by a throwing feature
            Controls.EndPass();
            _widgets.CommitPendingOnRelease();
            // restricted to the header so the resize grip and every control stay reachable
            GUI.DragWindow(_headerRect);
        }
    }

    // rects are computed once per event, grounds painted, then beginarea opens the two columns so
    // guilayout works inside each
    private static void LayoutShell()
    {
        var w = _windowRect.width;
        var h = _windowRect.height;
        _headerRect = new Rect(0f, 0f, w, Metrics.HeaderH);
        _footerRect = new Rect(0f, h - Metrics.FooterH, w, Metrics.FooterH);

        var fault = FeatureManager.SharedPatchFault;
        var faultHeight = 0f;
        if (fault != null)
        {
            // unbounded height by construction - sharedpatchfault is a join over harmony messages
            // wrapped in a sentence - so it is measured rather than assumed, and subtracted from
            // the content column instead of being crammed into the 28px footer
            faultHeight = MenuStyle.Wrapped.CalcHeight(new GUIContent(FaultText(fault)),
                Mathf.Max(1f, w - Metrics.SidebarW - Metrics.Pad * 2f)) + Metrics.GapM;
        }

        var bodyTop = _headerRect.yMax;
        // the fault strip is drawn only in the content column, so only that column loses the height to
        // it - giving the sidebar the reduced height too would leave its ground unpainted above the
        // footer, showing the window's crust through where mantle should be
        var bodyHeight = Mathf.Max(0f, _footerRect.y - bodyTop);
        var contentHeight = Mathf.Max(0f, bodyHeight - faultHeight);
        _sidebarRect = new Rect(0f, bodyTop, Metrics.SidebarW, bodyHeight);
        _contentRect = new Rect(Metrics.SidebarW, bodyTop, Mathf.Max(0f, w - Metrics.SidebarW), contentHeight);

        if (Event.current.type == EventType.Repaint)
        {
            Paint.Fill(_headerRect, Theme.TitleBar);
            Paint.Fill(_sidebarRect, Theme.SidebarGround);
            Paint.Fill(_contentRect, Theme.ContentGround);
            Paint.Fill(_footerRect, Theme.WindowGround);
        }

        if (fault == null)
            return;
        var strip = new Rect(_contentRect.x + Metrics.Pad, _contentRect.yMax,
            Mathf.Max(1f, _contentRect.width - Metrics.Pad * 2f), faultHeight);
        if (Event.current.type == EventType.Repaint)
            Paint.Text(strip, FaultText(fault), MenuStyle.Wrapped, Theme.Error);
    }

    // the two shared holders degrade differently, so one sentence cannot cover both. when only the
    // font holder faults, Return and decal interception are perfectly alive and Fonts has already
    // dropped to an os face on its own - claiming lost key interception there would send the reader
    // after the wrong problem. derived from the applied set rather than parsed out of the joined
    // message, and deterministic after Init, so the height measured from this text still matches
    // the text drawn from it
    private static string FaultText(string fault)
    {
        var input = !FeatureManager.SharedPatchHolderApplied(typeof(LegacyInputPatches));
        var font = !FeatureManager.SharedPatchHolderApplied(typeof(FontAssetPatches));
        var keys = "key interception inactive - Return may open the game's chat and '.' may toggle decals while typing";
        var face = "the bundled ui face is unavailable - the menu is drawn with a system font";
        if (input && font)
            return $"{keys}; {face} ({fault})";
        return input ? $"{keys} ({fault})" : $"{face} ({fault})";
    }

    private static void DrawHeader()
    {
        if (Event.current.type != EventType.Repaint)
            return;
        var title = new Rect(_headerRect.x + Metrics.Pad, _headerRect.y, _headerRect.width * 0.5f, _headerRect.height);
        Paint.Text(title, "HOWTOFISH", MenuStyle.H1, Theme.TextBody);
        var bind = _toggleKey.Value;
        var label = bind.IsBound ? bind.ToString() : "unbound";
        var chip = new Rect(_headerRect.xMax - Metrics.Pad - Metrics.ChipMinW,
            _headerRect.center.y - Metrics.RowH * 0.5f, Metrics.ChipMinW, Metrics.RowH);
        // painted, not interactive: the menu pane is the rebind control now, so the header chip is
        // a readout. that is the one behaviour change against the old footer, where it was both
        Paint.Frame(chip, Theme.ChipGround, Theme.Border, Metrics.Border, Metrics.RadiusS);
        Paint.Text(chip, label, MenuStyle.SmallRight, Theme.TextDim);
    }

    private static void EnsureActiveTabValid()
    {
        // the gear item is not a tab and is always listed, so the menu pane stays reachable even
        // if every feature faulted out of every tab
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

    private static void DrawSidebar()
    {
        GUILayout.BeginArea(_sidebarRect);
        try
        {
            GUILayout.Space(Metrics.GapM);
            foreach (var tab in TabValues)
            {
                // a tab renders only if at least one feature registered under it
                if (!TabHasEntries(tab))
                    continue;
                if (SidebarItem(Icons.ForTab(tab), tab.ToString(), tab == _activeTab && !_menuPane))
                {
                    _activeTab = tab;
                    _menuPane = false;
                }
            }
            GUILayout.Space(Metrics.GapM);
            SidebarSeparator();
            if (SidebarItem(MenuIcon.Gear, "Menu", _menuPane))
                _menuPane = true;
        }
        finally
        {
            // a throwing item must not leave an area open and corrupt the rest of the frame
            GUILayout.EndArea();
        }
    }

    private static bool SidebarItem(MenuIcon icon, string label, bool selected)
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(Metrics.SidebarItemH), GUILayout.ExpandWidth(true));
        var it = Controls.Begin(rect);
        if (Event.current.type == EventType.Repaint)
        {
            if (selected)
            {
                Paint.Fill(rect, Theme.CardGround);
                Paint.Fill(new Rect(rect.x, rect.y, Metrics.AccentBarW, rect.height), Theme.Primary);
            }
            else if (it.Hover)
            {
                Paint.Fill(rect, Theme.CardGround);
            }
            var iconBox = new Rect(rect.x + Metrics.GapM, rect.center.y - Metrics.IconSize * 0.5f,
                Metrics.IconSize, Metrics.IconSize);
            Icons.Draw(icon, iconBox, selected ? Theme.Primary : Theme.TextDim);
            Paint.Text(new Rect(iconBox.xMax + Metrics.GapM, rect.y, rect.width, rect.height),
                label, MenuStyle.Body, selected ? Theme.TextBody : Theme.TextDim);
        }
        return it.Clicked;
    }

    private static void SidebarSeparator()
    {
        var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
            GUILayout.Height(Metrics.GapM), GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint)
            Paint.Fill(new Rect(rect.x + Metrics.GapM, rect.center.y, rect.width - Metrics.GapM * 2f, Metrics.Border),
                Theme.Separator);
    }

    private static bool TabHasEntries(Tab tab)
    {
        foreach (var entry in FeatureManager.Entries)
            if (entry.Tab == tab)
                return true;
        return false;
    }

    private static void DrawContent()
    {
        GUILayout.BeginArea(new Rect(_contentRect.x + Metrics.Pad, _contentRect.y + Metrics.Pad,
            Mathf.Max(1f, _contentRect.width - Metrics.Pad * 2f),
            Mathf.Max(1f, _contentRect.height - Metrics.Pad * 2f)));
        try
        {
            if (_menuPane)
            {
                DrawMenuPane();
                return;
            }
            DrawSearchField();
            _scroll.TryGetValue(_activeTab, out var scroll);
            // the brief's four-style BeginScrollView call does not compile - GUILayout.BeginScrollView
            // takes at most three GUIStyle arguments (horizontal, vertical, background), so this omits
            // a horizontal bar and a scroll-view background. a thumb was never an argument to omit:
            // imgui resolves one as a skin lookup for the vertical style's name plus "thumb", which is
            // why menustyle.scrollbar carries the built-in scrollbar's name
            scroll = GUILayout.BeginScrollView(scroll, false, true, GUIStyle.none, MenuStyle.Scrollbar, GUIStyle.none);
            _scroll[_activeTab] = scroll;
            try
            {
                if (_query.Length == 0)
                {
                    foreach (var entry in FeatureManager.Entries)
                        if (entry.Tab == _activeTab)
                            DrawCard(entry);
                }
                else
                {
                    DrawSearchResults();
                }
            }
            finally
            {
                GUILayout.EndScrollView();
            }
        }
        finally
        {
            // a feature throwing inside the content column cannot leave an area open
            GUILayout.EndArea();
        }
    }

    private static void DrawSearchField()
    {
        // one stable name, because there is exactly one search field per pass
        var next = _widgets.TextField("modmenu.search", _search, "search settings");
        if (next != _search)
        {
            _search = next;
            _query = MenuSearch.Normalize(next);
        }
        GUILayout.Space(Metrics.GapM);
    }

    // results span every tab, grouped under a caption, because a user who searched has stopped
    // thinking in tabs
    private static void DrawSearchResults()
    {
        var any = false;
        foreach (var tab in TabValues)
        {
            var captionDrawn = false;
            foreach (var entry in FeatureManager.Entries)
            {
                if (entry.Tab != tab || !CardMatches(entry))
                    continue;
                if (!captionDrawn)
                {
                    _widgets.Dim(tab.ToString());
                    captionDrawn = true;
                }
                any = true;
                DrawCard(entry, forceExpanded: true);
            }
        }
        if (!any)
            _widgets.Dim("no matches");
    }

    private static bool CardMatches(FeatureEntry entry)
    {
        if (entry.Fault != null)
            return MenuSearch.Matches(entry.Name, _query);
        var feature = entry.Feature;
        var keys = new string[feature.DeclaredSettings.Count];
        for (var i = 0; i < keys.Length; i++)
            keys[i] = feature.DeclaredSettings[i].Key;
        return MenuSearch.Matches(feature.Name, keys, _query);
    }

    private static void DrawMenuPane()
    {
        _widgets.Header("Menu");
        _widgets.Slider(_uiScale);
        _widgets.Choice(_accent);
        _widgets.HotkeyRow("Menu Key", _toggleKey);
        _widgets.Separator();
        _widgets.Dim("scale and accent apply immediately; a hand-edited cfg applies at the next launch");

        // the second and last writer of each static mirror. featuremanager syncs only "Enabled", so
        // nothing else would ever push a changed accent or scale into theme and metrics.
        // compared rather than assigned unconditionally so a scale drag does not re-clamp its own
        // value back into the setting every frame
        if (_accent.Value != Theme.ActiveAccent)
            Theme.SetAccent(_accent.Value);
        if (!Mathf.Approximately(_uiScale.Value, Metrics.Scale))
            Metrics.Scale = _uiScale.Value;
    }

    private static void DrawCard(FeatureEntry entry, bool forceExpanded = false)
    {
        var faulted = entry.Fault != null;
        var feature = entry.Feature;
        var enabled = !faulted && feature.IsEnabled;

        GUILayout.BeginVertical(MenuStyle.Card(faulted));
        try
        {
            var header = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
                GUILayout.Height(Metrics.CardHeaderH), GUILayout.ExpandWidth(true));
            var expanded = DrawCardHeader(entry, header, faulted, enabled, forceExpanded);

            if (faulted)
            {
                _widgets.Error(entry.Fault);
            }
            else if (entry.MenuFault != null)
            {
                // the settings block is suppressed rather than retried: featuremanager stopped
                // dispatching onmenu here after it threw three frames running, and the card would
                // otherwise expand onto nothing with no sign of why
                _widgets.Error(entry.MenuFault);
            }
            else if (expanded)
            {
                if (!string.IsNullOrEmpty(feature.Description))
                    _widgets.Dim(feature.Description);
                // indented settings block; guilayout owns the stacking, we only shift the column
                GUILayout.BeginHorizontal();
                GUILayout.Space(Metrics.GapL);
                GUILayout.BeginVertical();
                _widgets.SearchQuery = _query;
                try
                {
                    FeatureManager.InvokeOnMenu(entry, _widgets);
                }
                finally
                {
                    // cleared in the finally: a throwing onmenu must not leave the next card dimmed
                    _widgets.SearchQuery = string.Empty;
                    GUILayout.EndVertical();
                    GUILayout.EndHorizontal();
                }
            }
        }
        finally
        {
            GUILayout.EndVertical();
        }

        // the accent bar is the one part of the card whose rect is only known AFTER the children,
        // so it is painted here rather than baked into the style's nine-slice. getlastrect is the
        // group's rect and is valid on every event but layout
        if (enabled && Event.current.type == EventType.Repaint)
        {
            var card = GUILayoutUtility.GetLastRect();
            Paint.Fill(new Rect(card.x, card.y, Metrics.AccentBarW, card.height), Theme.Primary, Metrics.Border);
        }
    }

    // returns whether the settings block should render this pass
    private static bool DrawCardHeader(FeatureEntry entry, Rect header, bool faulted, bool enabled, bool forceExpanded)
    {
        var feature = entry.Feature;
        var name = faulted ? entry.Name : feature.Name;
        var icon = faulted ? MenuIcon.Warning
            : feature.Icon != MenuIcon.None ? feature.Icon : Icons.ForTab(entry.Tab);

        var chevronBox = new Rect(header.xMax - Metrics.IconSize - Metrics.GapS,
            header.center.y - Metrics.IconSize * 0.5f, Metrics.IconSize, Metrics.IconSize);
        var switchRect = new Rect(chevronBox.x - Metrics.GapM - Metrics.SwitchW,
            header.center.y - Metrics.SwitchH * 0.5f, Metrics.SwitchW, Metrics.SwitchH);
        // sized off the label like the laid-out rows: a fixed chipminw clips the longest binds, and
        // the name text beside it is already clamped to whatever the chip leaves
        var chipW = faulted ? Metrics.ChipMinW : Widgets.ChipWidth(feature.Hotkey);
        var chipRect = new Rect(switchRect.x - Metrics.GapM - chipW,
            header.center.y - Metrics.RowH * 0.5f, chipW, Metrics.RowH);

        // the strip, not the whole card: a hover tint over an expanded settings block would follow
        // the mouse across every row in it. this is a plain rect test rather than controls.begin -
        // begin claims hotcontrol and uses() the mousedown whenever the pointer is inside its rect,
        // and a used event makes every LATER begin in the pass inert. the strip's rect covers the
        // chip, switch and chevron, so its begin cannot run before theirs or none of the three would
        // ever see a click - see the comment at the strip's begin below
        var stripHover = header.Contains(Event.current.mousePosition);
        if (Event.current.type == EventType.Repaint)
        {
            if (stripHover)
                Paint.Fill(header, Theme.CardHover, Metrics.RadiusS);
            var iconBox = new Rect(header.x, header.center.y - Metrics.IconSize * 0.5f,
                Metrics.IconSize, Metrics.IconSize);
            Icons.Draw(icon, iconBox, faulted ? Theme.Error : enabled ? Theme.Primary : Theme.TextDim);
            Paint.Text(new Rect(iconBox.xMax + Metrics.GapM, header.y,
                    Mathf.Max(1f, chipRect.x - iconBox.xMax - Metrics.GapM * 2f), header.height),
                name, MenuStyle.Body, faulted ? Theme.TextDim : Theme.TextBody);
        }

        var saved = GUI.enabled;
        if (faulted)
        {
            // faulted features stay listed but their switch is dead: setenabled refuses them
            // anyway, and a live-looking control that does nothing is worse than a dead one
            GUI.enabled = false;
            Controls.Switch(switchRect, false);
            GUI.enabled = saved;
            // the strip's begin runs LAST on purpose: begin uses the mousedown when the pointer is inside its
            // rect, and a used event makes every later begin in the pass inert - so claiming the whole header
            // first would leave the chip, switch and chevron permanently unclickable. the faulted card has
            // neither, but the disabled switch above still needs the same ordering, and the strip is still
            // begun here (its result unused) so the control-id stream matches every other event for this card
            Controls.Begin(header, null);
            // expansion is meaningless with no settings block to show
            return false;
        }

        _widgets.HotkeyChipAt(chipRect, feature.Hotkey);

        var nextEnabled = Controls.Switch(switchRect, feature.IsEnabled, feature.Description);
        if (nextEnabled != feature.IsEnabled)
            FeatureManager.SetEnabled(feature, nextEnabled);

        var persisted = feature.Expanded.Value;
        // forced for the duration of the query only, and never written: a search must not silently
        // rearrange the menu you come back to
        var expanded = persisted || forceExpanded;
        var chevron = Controls.Begin(chevronBox);
        if (Event.current.type == EventType.Repaint)
            Icons.Draw(expanded ? MenuIcon.ChevronDown : MenuIcon.ChevronRight, chevronBox,
                chevron.Hover ? Theme.TextBody : Theme.TextDim);

        // the strip's begin runs LAST on purpose: begin uses the mousedown when the pointer is inside its
        // rect, and a used event makes every later begin in the pass inert - so claiming the whole header
        // first would leave the chip, switch and chevron permanently unclickable
        var strip = Controls.Begin(header, feature.Description);

        // clicking the header strip anywhere outside the three controls also toggles expansion,
        // which is what makes a 34px row a comfortable target
        if (chevron.Clicked || (strip.Clicked && !switchRect.Contains(Event.current.mousePosition)
                                && !chipRect.Contains(Event.current.mousePosition)))
        {
            // persists the opposite of what is DISPLAYED, not of the raw stored value - the same
            // correction sectionheader carries. flipping the persisted value instead would, for a
            // card open only because the search forced it, write "expanded" from a click that
            // visibly did nothing and leave it expanded once the query was cleared
            feature.Expanded.Value = !expanded;
            _widgets.MarkDirty();
            expanded = !expanded || forceExpanded;
        }
        return expanded;
    }

    private static void DrawFooter()
    {
        if (Event.current.type != EventType.Repaint)
            return;
        // exactly one row: the tooltip. the menu-key chip is not duplicated here - the header shows
        // it and the menu pane rebinds it
        var rect = new Rect(_footerRect.x + Metrics.Pad, _footerRect.y,
            Mathf.Max(1f, _footerRect.width - Metrics.Pad * 2f - Metrics.GripSize), _footerRect.height);
        Paint.Text(rect, GUI.tooltip ?? string.Empty, MenuStyle.Small, Theme.TextDim);
    }

    private static void DrawGrip()
    {
        var rect = new Rect(_windowRect.width - Metrics.GripSize, _windowRect.height - Metrics.GripSize,
            Metrics.GripSize, Metrics.GripSize);
        var it = Controls.Begin(rect);
        if (it.Held && Event.current.type == EventType.MouseDrag)
        {
            var resized = WindowMath.Resize(new Rect(_windowRect.position, _windowRect.size),
                Event.current.delta, Metrics.MinWindowWidth, Metrics.MinWindowHeight,
                Screen.width, Screen.height);
            _pendingSize = resized.size;
            Event.current.Use();
        }
        if (Event.current.type == EventType.Repaint)
            Icons.Draw(MenuIcon.Grip, rect, it.Hover || it.Held ? Theme.TextDim : Theme.TextDisabled);
    }

    private static void CommitWindowRect()
    {
        if (!_rectDirty || _windowPos == null || !_windowPos.IsBound || !_windowSize.IsBound)
            return;
        _windowPos.Value = _windowRect.position;
        _windowSize.Value = _windowRect.size;
        // auto-save is off, so the moved or resized window reaches disk only through this explicit
        // save; stay dirty on failure so it is retried at the next commit point
        if (FeatureManager.SaveConfig())
            _rectDirty = false;
    }

    private static void ClampToScreen()
        => _windowRect = WindowMath.ClampToScreen(_windowRect, Screen.width, Screen.height);
}
