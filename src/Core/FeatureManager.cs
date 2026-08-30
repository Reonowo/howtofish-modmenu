using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace HowToFish.ModMenu.Core;

internal enum LifecyclePhase
{
    Update,
    LateUpdate,
    Menu,
    WorldGui,
    Count,
}

// registry row: faulted features stay listed so the menu can render them greyed out with their error
internal sealed class FeatureEntry
{
    public Type Type;
    public Feature Feature;      // null when construction failed
    public string Name;          // feature.Name, or the clr type name when construction failed
    public Tab Tab = Tab.Misc;   // misc fallback when construction failed (real tab unknowable)
    public string Fault;         // null = healthy
    // null = healthy. set when the MENU phase trips the auto-disable threshold. that phase is the
    // one dispatch not gated on isenabled - a card renders its settings block whenever it is
    // expanded - so setenabled(false) does not stop a throwing onmenu and the threshold would be
    // re-hit every three frames forever. kept separate from fault, which kills the whole feature:
    // a feature whose menu row throws may still update perfectly well
    public string MenuFault;
    public Harmony Harmony;      // null when the feature declares no patches

    public readonly int[] ConsecutiveFaults = new int[(int)LifecyclePhase.Count];
    public readonly float[] NextLogTime = new float[(int)LifecyclePhase.Count];
    public readonly int[] LastFaultFrame = CreateUnsetFrames();

    private static int[] CreateUnsetFrames()
    {
        var frames = new int[(int)LifecyclePhase.Count];
        for (var i = 0; i < frames.Length; i++)
            frames[i] = -1;
        return frames;
    }
}

public static class FeatureManager
{
    internal static readonly List<FeatureEntry> Entries = new List<FeatureEntry>();
    internal static ManualLogSource Log;

    private static ConfigFile _config;

    public static void Init(ConfigFile config, ManualLogSource log)
    {
        _config = config;
        Log = log;
        DiscoverAndConstruct();
        FaultDuplicateNames();
        BindSettings();
        PublishInstances();
        ApplyPatches();
        ApplySharedPatches();
        _config.SettingChanged += OnSettingChanged;
        _config.ConfigReloaded += OnConfigReloaded;
        // activation is NOT done here: plugin.awake calls activatepersisted once the frame loop
        // exists, so a startup failure cannot strand features enabled with no menu to switch off
        Log.LogInfo($"features: {Entries.Count} discovered, {CountHealthy()} healthy");
    }

    // auto-save is off (plugin.awake), so every commit point routes its disk write through here.
    // a disk error must never take down a frame or a toggle; callers with dirty flags keep them
    // set on failure so the change is retried at the next commit point (a save writes the whole
    // file, so any later success flushes every earlier in-memory change)
    internal static bool SaveConfig()
    {
        if (_config == null)
            return false;
        try
        {
            _config.Save();
            _saveRetryPending = false;
            return true;
        }
        catch (Exception e)
        {
            _saveRetryPending = true;
            // retries can arrive repeatedly while a save keeps failing, so throttle the warning
            if (UnityEngine.Time.unscaledTime >= _nextSaveWarning)
            {
                _nextSaveWarning = UnityEngine.Time.unscaledTime + LogThrottleSeconds;
                Log?.LogWarning($"config save failed: {e.Message}");
            }
            return false;
        }
    }

    // flagless commit paths (enable transitions, rebinds) have no dirty marker of their own;
    // a failed write from them is retried here, driven from menu close and shutdown
    internal static void RetryPendingSave()
    {
        if (_saveRetryPending)
            SaveConfig();
    }

    private static bool _saveRetryPending;
    private static float _nextSaveWarning;

    private static void DiscoverAndConstruct()
    {
        Type[] types;
        try
        {
            types = typeof(FeatureManager).Assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            types = e.Types;  // use the loadable subset
        }

        foreach (var type in types)
        {
            if (type == null || type.IsAbstract || !typeof(Feature).IsAssignableFrom(type))
                continue;
            var entry = new FeatureEntry { Type = type, Name = type.Name };
            Entries.Add(entry);
            try
            {
                entry.Feature = (Feature)Activator.CreateInstance(type);
                entry.Name = entry.Feature.Name;
                entry.Tab = entry.Feature.Tab;
                if (string.IsNullOrWhiteSpace(entry.Name))
                    throw new InvalidOperationException("feature name is null or empty");
            }
            catch (Exception e)
            {
                entry.Feature = null;
                // a name getter that returned null must not escape construction: a null key
                // would blow up the duplicate-name dictionary outside per-feature isolation
                entry.Name ??= type.Name;
                Fail(entry, "construction", e);
            }
        }

        // reflection enumeration order is unspecified; sort for a stable menu
        Entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static void FaultDuplicateNames()
    {
        var byName = new Dictionary<string, List<FeatureEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Entries)
        {
            if (!byName.TryGetValue(entry.Name, out var group))
                byName[entry.Name] = group = new List<FeatureEntry>();
            group.Add(entry);
        }
        foreach (var group in byName.Values)
        {
            if (group.Count < 2)
                continue;
            // no order-dependent winner: every member of a duplicate group is faulted
            foreach (var entry in group)
                entry.Fault ??= $"duplicate feature name '{entry.Name}'";
        }
    }

    private static void BindSettings()
    {
        foreach (var entry in Entries)
        {
            if (entry.Fault != null)
                continue;
            try
            {
                var feature = entry.Feature;
                feature.Enabled.Bind(_config, entry.Name);
                feature.Hotkey.Bind(_config, entry.Name);
                feature.Expanded.Bind(_config, entry.Name);
                foreach (var setting in feature.DeclaredSettings)
                    setting.Bind(_config, entry.Name);
            }
            catch (Exception e)
            {
                Fail(entry, "config binding", e);
            }
        }
    }

    private static void PublishInstances()
    {
        foreach (var entry in Entries)
        {
            if (entry.Fault != null)
                continue;
            try
            {
                SetTypedInstance(entry.Type, entry.Feature);
            }
            catch (Exception e)
            {
                Fail(entry, "instance publish", e);
            }
        }
    }

    // walks to the closed feature<tself> base and sets its static instance property.
    // publishing happens only after construction + binding succeed; startup failures clear it again
    internal static void SetTypedInstance(Type featureType, Feature value)
    {
        for (var t = featureType; t != null; t = t.BaseType)
        {
            if (!t.IsGenericType || t.GetGenericTypeDefinition() != typeof(Feature<>))
                continue;
            t.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                .SetValue(null, value);
            return;
        }
        // deriving feature directly (not feature<tself>) is legal; nothing to publish
    }

    // patch once, gate on flag: patches stay applied for the whole session and their bodies
    // early-out on instance/isenabled; the only unpatch is this startup-failure rollback
    private static void ApplyPatches()
    {
        foreach (var entry in Entries)
        {
            if (entry.Fault != null)
                continue;

            // discovery is inside the per-feature isolation too: getcustomattributes materializes
            // the harmonypatch attribute, which throws a load error when a patch attribute
            // references a game type that no longer exists — that must fault one feature, not init
            try
            {
                var patchClasses = DiscoverPatchClasses(entry.Type);
                if (patchClasses.Count == 0)
                    continue;

                // id from the clr type verbatim, not the display name: any lossy normalization
                // (space stripping, lowercasing) could collapse two features onto one id and
                // unpatchself would tear down both features' patches
                entry.Harmony = new Harmony("howtofish.modmenu." + entry.Type.FullName);
                foreach (var patchClass in patchClasses)
                    entry.Harmony.CreateClassProcessor(patchClass).Patch();
            }
            catch (Exception e)
            {
                // roll back so nothing stays half-applied, then exclude the feature but keep it listed
                if (entry.Harmony != null)
                {
                    try
                    {
                        entry.Harmony.UnpatchSelf();
                    }
                    catch (Exception rollback)
                    {
                        Log.LogError($"unpatch rollback for '{entry.Name}' failed\n{rollback}");
                    }
                    entry.Harmony = null;
                }
                Fail(entry, "patch", e);
                SetTypedInstance(entry.Type, null);
            }
        }
    }

    // nested-[harmonypatch] discovery shared by applypatches and applysharedpatches. callers must
    // keep this inside their own try: materializing the attribute can throw a load error, and that
    // must fault the one owner (feature or holder) being scanned, not init
    private static List<Type> DiscoverPatchClasses(Type owner)
    {
        var patchClasses = new List<Type>();
        foreach (var nested in owner.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            if (nested.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0)
                patchClasses.Add(nested);
        return patchClasses;
    }

    // menu-wide patches that no feature owns. applypatches only ever discovers classes nested
    // inside a feature, so a standalone patch class compiles, deploys and silently does nothing;
    // holders listed here get the same discovery, the same per-holder rollback and their own
    // harmony id. their bodies must gate on menu state, never on a feature's isenabled - that is
    // the whole point of not nesting them in a feature whose startup could fault
    internal static readonly Type[] SharedPatchHolders = { typeof(UI.LegacyInputPatches), typeof(UI.FontAssetPatches) };

    private static readonly List<string> _sharedPatchFaults = new List<string>();

    private static readonly List<Type> _appliedSharedHolders = new List<Type>();

    // a faulted holder has rolled its patches back, so a caller whose fallback depends on them must
    // be able to ask rather than assume. sharedpatchfault reports the same state as prose for the
    // footer; this answers it per holder, for code that has to change behaviour on the answer
    internal static bool SharedPatchHolderApplied(Type holder) => _appliedSharedHolders.Contains(holder);

    // null while every shared holder applied. a faulted FEATURE greys out its own row with its
    // error, but a shared holder has no row, so without this a failed holder is visible only in the
    // bepinex log - the menu would go on offering a text field while return silently opened the
    // game's chat box. the menu footer renders this so the loss is stated rather than discovered
    public static string SharedPatchFault
        => _sharedPatchFaults.Count == 0 ? null : string.Join("; ", _sharedPatchFaults.ToArray());

    private static void ApplySharedPatches()
    {
        _sharedPatchFaults.Clear();
        _appliedSharedHolders.Clear();
        foreach (var holder in SharedPatchHolders)
        {
            Harmony harmony = null;
            try
            {
                var patchClasses = DiscoverPatchClasses(holder);
                if (patchClasses.Count == 0)
                    continue;
                harmony = new Harmony("howtofish.modmenu.shared." + holder.FullName);
                foreach (var patchClass in patchClasses)
                    harmony.CreateClassProcessor(patchClass).Patch();
                // recorded only once every class in the holder is live, so a partial apply that
                // then rolled back never reads as applied
                _appliedSharedHolders.Add(holder);
            }
            catch (Exception e)
            {
                // there is no feature row to grey out here, so a failed holder rolls back, records
                // the fault for sharedpatchfault and lets startup continue: the menu still works,
                // one protection short, and the footer says so instead of failing open in silence
                if (harmony != null)
                {
                    try
                    {
                        harmony.UnpatchSelf();
                    }
                    catch (Exception rollback)
                    {
                        Log.LogError($"shared patch rollback for '{holder.Name}' failed\n{rollback}");
                    }
                }
                _sharedPatchFaults.Add($"{holder.Name}: {e.Message}");
                Log.LogError($"shared patch holder '{holder.Name}' failed\n{e}");
            }
        }
    }

    // must run after init: applypatches has validated every patch by then, so no onenabled
    // can run before patch validation
    public static void ActivatePersisted()
    {
        foreach (var entry in Entries)
            if (entry.Fault == null && entry.Feature.Enabled.Value)
                SetEnabled(entry.Feature, true);
    }

    // the single enabled transition: widget checkbox, hotkey flip, persisted-on at load,
    // auto-disable, and hand-edited config reload all route through here
    public static void SetEnabled(Feature feature, bool enabled)
    {
        var entry = EntryOf(feature);
        if (entry == null)
            return;
        if (enabled && entry.Fault != null)
            return;  // faulted features cannot be enabled
        if (feature.IsEnabled == enabled)
            return;

        // runtime state first: the entry write below fires settingchanged, whose handler
        // compares against isenabled and no-ops when they already agree
        feature.IsEnabled = enabled;
        if (feature.Enabled.IsBound)
            feature.Enabled.Value = enabled;

        if (enabled)
        {
            try
            {
                feature.OnEnabled();
            }
            catch (Exception e)
            {
                // an exception in onenabled reverts the toggle immediately and faults the feature
                feature.IsEnabled = false;
                if (feature.Enabled.IsBound)
                    feature.Enabled.Value = false;
                Fail(entry, "OnEnabled", e);
                // the fault is permanent for this session, so clear the typed instance as well;
                // patches stay applied (patch-once) but their instance gate is now null and inert
                SetTypedInstance(entry.Type, null);
            }
        }
        else
        {
            try
            {
                feature.OnDisabled();
            }
            catch (Exception e)
            {
                // the disable stands regardless
                Log.LogError($"feature '{entry.Name}' OnDisabled threw (disable stands)\n{e}");
            }
        }

        // a real transition happened, so persist it: auto-save is off
        SaveConfig();
    }

    internal static FeatureEntry EntryOf(Feature feature)
    {
        foreach (var entry in Entries)
            if (ReferenceEquals(entry.Feature, feature))
                return entry;
        return null;
    }

    private static void OnSettingChanged(object sender, SettingChangedEventArgs args)
    {
        var definition = args.ChangedSetting.Definition;
        if (definition.Key != "Enabled")
            return;
        foreach (var entry in Entries)
        {
            if (entry.Feature == null || entry.Name != definition.Section)
                continue;
            var persisted = (bool)args.ChangedSetting.BoxedValue;
            if (persisted != entry.Feature.IsEnabled)
                SetEnabled(entry.Feature, persisted);
            return;
        }
    }

    private static void OnConfigReloaded(object sender, EventArgs args)
    {
        foreach (var entry in Entries)
        {
            if (entry.Fault != null || !entry.Feature.Enabled.IsBound)
                continue;
            if (entry.Feature.Enabled.Value != entry.Feature.IsEnabled)
                SetEnabled(entry.Feature, entry.Feature.Enabled.Value);
        }
    }

    private static void Fail(FeatureEntry entry, string stage, Exception e)
    {
        if (e is TargetInvocationException tie && tie.InnerException != null)
            e = tie.InnerException;
        entry.Fault = $"{stage} failed: {e.GetType().Name}: {e.Message}";
        Log.LogError($"feature '{entry.Name}' {stage} failed\n{e}");
    }

    private static int CountHealthy()
    {
        var healthy = 0;
        foreach (var entry in Entries)
            if (entry.Fault == null)
                healthy++;
        return healthy;
    }

    private const float LogThrottleSeconds = 5f;
    private const int AutoDisableAfter = 3;

    private static readonly Action<Feature> CallUpdate = f => f.OnUpdate();
    private static readonly Action<Feature> CallLateUpdate = f => f.OnLateUpdate();
    private static readonly Action<Feature> CallWorldGui = f => f.OnWorldGUI();
    private static readonly Action<Feature> CallMenu = f => f.OnMenu(_menuWidgets);
    private static UI.Widgets _menuWidgets;

    public static void Tick()
    {
        PollHotkeys();
        foreach (var entry in Entries)
            if (entry.Fault == null && entry.Feature.IsEnabled)
                InvokePerFrame(entry, LifecyclePhase.Update, CallUpdate);
    }

    public static void LateTick()
    {
        foreach (var entry in Entries)
            if (entry.Fault == null && entry.Feature.IsEnabled)
                InvokePerFrame(entry, LifecyclePhase.LateUpdate, CallLateUpdate);
    }

    // host calls this on repaint events only; runs before the menu window so the menu draws on top
    public static void WorldGuiTick()
    {
        foreach (var entry in Entries)
            if (entry.Fault == null && entry.Feature.IsEnabled)
                InvokeGuiPhase(entry, LifecyclePhase.WorldGui, CallWorldGui);
    }

    internal static void InvokeOnMenu(FeatureEntry entry, UI.Widgets widgets)
    {
        if (entry.Fault != null || entry.MenuFault != null || entry.Feature == null)
            return;
        _menuWidgets = widgets;
        InvokeGuiPhase(entry, LifecyclePhase.Menu, CallMenu);
        _menuWidgets = null;
    }

    private static void PollHotkeys()
    {
        if (HotkeyCapture.SuppressThisFrame)
            return;
        // keypoll reads keyboard.current directly, which disabling the game's action maps does not
        // touch, so a letter bound to a feature toggle would also fire while it is being typed into
        // a menu search box. returning early is right HERE because a framework hotkey is an edge
        // poll with no held state to latch
        if (UI.Controls.AnyTextFieldFocused)
            return;
        foreach (var entry in Entries)
        {
            if (entry.Fault != null)
                continue;
            var bind = entry.Feature.Hotkey.Value;
            // framework hotkeys are toggle-only: they flip enabled, nothing else
            if (bind.IsBound && KeyPoll.WasPressed(bind))
                SetEnabled(entry.Feature, !entry.Feature.IsEnabled);
        }
    }

    private static void InvokePerFrame(FeatureEntry entry, LifecyclePhase phase, Action<Feature> call)
    {
        try
        {
            call(entry.Feature);
            entry.ConsecutiveFaults[(int)phase] = 0;
        }
        catch (Exception e)
        {
            HandleFrameFault(entry, phase, e);
        }
    }

    // gui phases additionally save/restore imgui globals; an unbalanced guilayout stack left by
    // a throwing custom onmenu is the accepted blast radius (garbled until the next imgui event)
    private static void InvokeGuiPhase(FeatureEntry entry, LifecyclePhase phase, Action<Feature> call)
    {
        var savedSkin = UnityEngine.GUI.skin;
        var savedColor = UnityEngine.GUI.color;
        var savedContentColor = UnityEngine.GUI.contentColor;
        var savedBackgroundColor = UnityEngine.GUI.backgroundColor;
        var savedMatrix = UnityEngine.GUI.matrix;
        var savedEnabled = UnityEngine.GUI.enabled;
        try
        {
            call(entry.Feature);
            entry.ConsecutiveFaults[(int)phase] = 0;
        }
        catch (Exception e)
        {
            HandleFrameFault(entry, phase, e);
        }
        finally
        {
            UnityEngine.GUI.skin = savedSkin;
            UnityEngine.GUI.color = savedColor;
            UnityEngine.GUI.contentColor = savedContentColor;
            UnityEngine.GUI.backgroundColor = savedBackgroundColor;
            UnityEngine.GUI.matrix = savedMatrix;
            UnityEngine.GUI.enabled = savedEnabled;
        }
    }

    private static void HandleFrameFault(FeatureEntry entry, LifecyclePhase phase, Exception e)
    {
        var slot = (int)phase;
        // gui phases fire several imgui events per frame (layout/repaint plus a pair per input),
        // so count at most one fault per frame - a single-frame transient must not hit the
        // threshold; any successful invocation still resets the streak
        var frame = UnityEngine.Time.frameCount;
        if (entry.LastFaultFrame[slot] != frame)
        {
            entry.LastFaultFrame[slot] = frame;
            entry.ConsecutiveFaults[slot]++;
        }
        if (UnityEngine.Time.unscaledTime >= entry.NextLogTime[slot])
        {
            entry.NextLogTime[slot] = UnityEngine.Time.unscaledTime + LogThrottleSeconds;
            Log.LogError($"feature '{entry.Name}' {phase} threw ({entry.ConsecutiveFaults[slot]} consecutive frames)\n{e}");
        }
        if (entry.ConsecutiveFaults[slot] >= AutoDisableAfter)
        {
            entry.ConsecutiveFaults[slot] = 0;
            entry.LastFaultFrame[slot] = -1;
            // clear the throttle too, so re-enabling inside the window still logs the stack
            entry.NextLogTime[slot] = 0f;
            Log.LogWarning($"feature '{entry.Name}' auto-disabled after {AutoDisableAfter} consecutive frames of {phase} errors");
            SetEnabled(entry.Feature, false);
            // every other phase stops dispatching the moment setenabled clears isenabled; the menu
            // phase does not, so without this the counter re-arms and the threshold fires again
            // three frames later, forever, logging an unthrottled warning each time
            if (phase == LifecyclePhase.Menu)
                entry.MenuFault = $"menu rendering failed: {e.GetType().Name}: {e.Message}";
        }
    }
}
