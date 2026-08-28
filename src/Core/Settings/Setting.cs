using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace HowToFish.ModMenu.Core.Settings;

public enum SettingKind
{
    None,    // framework-internal, never rendered by RenderDeclared
    Toggle,
    Slider,
    Choice,
    Color,
    Hotkey,
    Section, // a collapsible header; persists its collapsed state like any other setting
}

public abstract class SettingBase
{
    public string Key { get; }
    public string Description { get; }
    public SettingKind Kind { get; }
    public int Order { get; internal set; } = -1;

    public abstract Type ValueType { get; }
    public abstract object BoxedValue { get; set; }
    public abstract bool IsBound { get; }

    internal abstract void Bind(ConfigFile file, string section);

    protected SettingBase(string key, string description, SettingKind kind)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("setting key must be non-empty", nameof(key));
        Key = key;
        Description = description ?? string.Empty;
        Kind = kind;
    }
}

public sealed class Setting<T> : SettingBase
{
    public T DefaultValue { get; }
    public T Min { get; internal set; }
    public T Max { get; internal set; }

    private ConfigEntry<T> _entry;

    public Setting(string key, T defaultValue, string description, SettingKind kind)
        : base(key, description, kind)
    {
        DefaultValue = defaultValue;
    }

    public override bool IsBound => _entry != null;
    public override Type ValueType => typeof(T);

    public T Value
    {
        get
        {
            if (_entry == null)
                throw new InvalidOperationException($"setting '{Key}' read before bind");
            return _entry.Value;
        }
        set
        {
            if (_entry == null)
                throw new InvalidOperationException($"setting '{Key}' written before bind");
            // every entry set fires settingchanged, so only write actual changes
            if (!EqualityComparer<T>.Default.Equals(_entry.Value, value))
                _entry.Value = value;
        }
    }

    public override object BoxedValue
    {
        get => Value;
        set => Value = (T)value;
    }

    internal override void Bind(ConfigFile file, string section)
        => _entry = file.Bind(section, Key, DefaultValue, Description);
}
