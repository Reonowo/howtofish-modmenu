using System;
using BepInEx.Configuration;
using UnityEngine.InputSystem;

namespace HowToFish.ModMenu.Core;

// left and right mouse are deliberately absent: the game owns them, and binding either would fight
// the fire and ads controls on every click
public enum MouseButton
{
    None,
    Middle,
    Forward,
    Back,
}

/// <summary>A keyboard key or a bindable mouse button; at most one of the two is set.</summary>
// keypoll was keyboard-only, which is what made a mouse side-button bind impossible. this is the
// serialised shape of every hotkey in the mod, so its format is a persistence contract
public readonly struct Bind : IEquatable<Bind>
{
    private const string KeyPrefix = "Key.";
    private const string MousePrefix = "Mouse.";
    private const string UnboundText = "None";

    public static readonly Bind None = default;

    public Key Key { get; }
    public MouseButton Mouse { get; }

    private Bind(Key key, MouseButton mouse)
    {
        Key = key;
        Mouse = mouse;
    }

    public static Bind FromKey(Key key)
        => key == Key.None ? None : new Bind(key, MouseButton.None);

    public static Bind FromMouse(MouseButton button)
        => button == MouseButton.None ? None : new Bind(Key.None, button);

    public bool IsBound => Key != Key.None || Mouse != MouseButton.None;

    public override string ToString()
    {
        if (Mouse != MouseButton.None)
            return MousePrefix + Mouse;
        if (Key != Key.None)
            return KeyPrefix + Key;
        return UnboundText;
    }

    // never throws. configentrybase.setserializedvalue reports a throwing converter as a log
    // warning and keeps the default, which would read as a silent reset rather than a bad value
    public static Bind Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return None;
        var trimmed = text.Trim();
        if (trimmed.StartsWith(MousePrefix, StringComparison.OrdinalIgnoreCase))
            return Enum.TryParse<MouseButton>(trimmed.Substring(MousePrefix.Length), true, out var mouse)
                ? FromMouse(mouse)
                : None;
        if (trimmed.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase))
            return Enum.TryParse<Key>(trimmed.Substring(KeyPrefix.Length), true, out var prefixed)
                ? FromKey(prefixed)
                : None;
        // the migration path: every cfg written before this type existed holds a bare unity key
        // name, so a bare name parses as a keyboard bind rather than resetting to the default
        return Enum.TryParse<Key>(trimmed, true, out var bare) ? FromKey(bare) : None;
    }

    // setting<t>.bind is file.bind(section, key, default, description) on the open generic with no
    // per-type branch, so this registry entry is the whole of what makes setting<bind> persist.
    // it must run before featuremanager or menurenderer bind anything
    public static void RegisterConverter()
    {
        if (TomlTypeConverter.CanConvert(typeof(Bind)))
            return;
        TomlTypeConverter.AddConverter(typeof(Bind), new TypeConverter
        {
            ConvertToString = (value, _) => ((Bind)value).ToString(),
            ConvertToObject = (text, _) => Parse(text),
        });
    }

    // setting<t>.value only writes actual changes, and it compares through
    // equalitycomparer<t>.default - which picks up iequatable when the type implements it
    public bool Equals(Bind other) => Key == other.Key && Mouse == other.Mouse;

    public override bool Equals(object obj) => obj is Bind other && Equals(other);

    public override int GetHashCode() => ((int)Key * 397) ^ (int)Mouse;

    public static bool operator ==(Bind left, Bind right) => left.Equals(right);

    public static bool operator !=(Bind left, Bind right) => !left.Equals(right);
}
