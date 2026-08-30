using System;
using System.Collections.Generic;
using HowToFish.ModMenu.Core.Settings;
using HowToFish.ModMenu.UI;
using UnityEngine;

namespace HowToFish.ModMenu.Core;

// the extension contract: one concrete subclass per cheat, discovered by reflection.
// declare settings in the constructor via the protected builders; declaration order = menu render order
public abstract class Feature
{
    public abstract string Name { get; }        // config section + menu label; must be a plain constant
    public abstract Tab Tab { get; }
    public virtual string Description => null;  // tooltip

    // created by the base for every feature; bound by featuremanager, mutated only via setenabled
    public Setting<bool> Enabled { get; }
    public Setting<Bind> Hotkey { get; }

    // pure ui state, and the one framework setting the renderer writes directly: the
    // "setenabled is the only writer" invariant covers ENABLED state only. defaults false, and
    // independent of enabled by design - which means an already-enabled feature comes back
    // collapsed on the first launch after this change. that is one chevron click, then persisted;
    // defaulting it to the enabled state would make the default depend on load order and would
    // still be wrong the moment the feature is switched off
    public Setting<bool> Expanded { get; }

    // falls back to the tab's icon when none, so no existing feature has to change
    public virtual MenuIcon Icon => MenuIcon.None;

    // runtime enabled state; only featuremanager.setenabled writes this
    public bool IsEnabled { get; internal set; }

    internal readonly List<SettingBase> DeclaredSettings = new List<SettingBase>();

    protected Feature()
    {
        Enabled = new Setting<bool>("Enabled", false, "enable this feature", SettingKind.None);
        Hotkey = new Setting<Bind>("Hotkey", Bind.None, "toggle hotkey (None = unbound)", SettingKind.Hotkey);
        Expanded = new Setting<bool>("Expanded", false, "menu card expansion state", SettingKind.None);
    }

    protected Setting<bool> Toggle(string key, bool defaultValue, string description = null)
        => Declare(new Setting<bool>(key, defaultValue, description, SettingKind.Toggle));

    protected Setting<float> Slider(string key, float defaultValue, float min, float max, string description = null)
        => Declare(new Setting<float>(key, defaultValue, description, SettingKind.Slider) { Min = min, Max = max });

    protected Setting<TEnum> Choice<TEnum>(string key, TEnum defaultValue, string description = null)
        where TEnum : struct, Enum
        => Declare(new Setting<TEnum>(key, defaultValue, description, SettingKind.Choice));

    protected Setting<Color> ColorSetting(string key, Color defaultValue, string description = null)
        => Declare(new Setting<Color>(key, defaultValue, description, SettingKind.Color));

    protected Setting<Bind> HotkeySetting(string key, Bind defaultValue, string description = null)
        => Declare(new Setting<Bind>(key, defaultValue, description, SettingKind.Hotkey));

    // a section marker is an ordinary declared setting, so it binds and persists through the
    // existing config path (a collapsed section survives a restart) and its key flows through the
    // duplicate-key check for free. widgets draws it as a clickable header and skips the settings
    // that follow while it is collapsed; declaration order is still menu order, a marker just
    // divides the existing sequence
    protected Setting<bool> Section(string title, bool collapsedByDefault = true)
        => Declare(new Setting<bool>(title, collapsedByDefault, "click to collapse or expand", SettingKind.Section));

    private Setting<T> Declare<T>(Setting<T> setting)
    {
        if (setting.Key == "Enabled" || setting.Key == "Hotkey" || setting.Key == "Expanded")
            throw new InvalidOperationException($"setting key '{setting.Key}' is reserved by the framework");
        foreach (var existing in DeclaredSettings)
            if (existing.Key == setting.Key)
                throw new InvalidOperationException($"duplicate setting key '{setting.Key}'");
        setting.Order = DeclaredSettings.Count;
        DeclaredSettings.Add(setting);
        return setting;
    }

    public virtual void OnEnabled() { }
    public virtual void OnDisabled() { }
    public virtual void OnUpdate() { }
    public virtual void OnLateUpdate() { }
    public virtual void OnMenu(Widgets w) => w.RenderDeclared(this);
    public virtual void OnWorldGUI() { }
}

// statics are not polymorphic, so the self-type parameter gives every subclass its own typed
// instance for patch gating; featuremanager publishes it only after construction + binding succeed
public abstract class Feature<TSelf> : Feature where TSelf : Feature<TSelf>
{
    public static TSelf Instance { get; internal set; }
}
