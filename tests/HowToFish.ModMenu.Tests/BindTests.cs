using System;
using System.IO;
using BepInEx.Configuration;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Settings;
using UnityEngine.InputSystem;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class BindTests
{
    [Fact]
    public void KeyboardBindsRoundTrip()
    {
        var bind = Bind.FromKey(Key.LeftAlt);
        Assert.Equal("Key.LeftAlt", bind.ToString());
        Assert.Equal(bind, Bind.Parse(bind.ToString()));
        Assert.True(bind.IsBound);
    }

    [Fact]
    public void MouseBindsRoundTrip()
    {
        foreach (var button in new[] { MouseButton.Middle, MouseButton.Forward, MouseButton.Back })
        {
            var bind = Bind.FromMouse(button);
            Assert.Equal("Mouse." + button, bind.ToString());
            Assert.Equal(bind, Bind.Parse(bind.ToString()));
            Assert.True(bind.IsBound);
        }
    }

    [Fact]
    public void UnboundRoundTripsAsNone()
    {
        Assert.Equal("None", Bind.None.ToString());
        Assert.Equal(Bind.None, Bind.Parse("None"));
        Assert.False(Bind.None.IsBound);
        // both constructors normalise their own zero case onto the same value
        Assert.Equal(Bind.None, Bind.FromKey(Key.None));
        Assert.Equal(Bind.None, Bind.FromMouse(MouseButton.None));
    }

    [Fact]
    public void LegacyBareKeyNamesParse()
    {
        // the migration guarantee: every cfg written before this type existed holds a bare unity
        // key name, and resetting them all to their defaults would silently unbind every hotkey
        Assert.Equal(Bind.FromKey(Key.LeftAlt), Bind.Parse("LeftAlt"));
        Assert.Equal(Bind.FromKey(Key.Insert), Bind.Parse("Insert"));
        Assert.Equal(Bind.FromKey(Key.C), Bind.Parse("C"));
        Assert.Equal(Bind.None, Bind.Parse("None"));
    }

    [Fact]
    public void UnparseableInputYieldsNoneRatherThanThrowing()
    {
        // parse runs inside configfile.bind, which reports a throwing converter only as a log
        // warning - so failing closed here is what keeps a mangled cfg readable
        Assert.Equal(Bind.None, Bind.Parse("not-a-key"));
        Assert.Equal(Bind.None, Bind.Parse("Mouse.LeftButton"));
        Assert.Equal(Bind.None, Bind.Parse("Key.Nonsense"));
        Assert.Equal(Bind.None, Bind.Parse(string.Empty));
        Assert.Equal(Bind.None, Bind.Parse("   "));
        Assert.Equal(Bind.None, Bind.Parse(null));
    }

    [Fact]
    public void ALegacyCfgValueSurvivesARealConfigFileBind()
    {
        // the migration guarantee is about bepinex's converter registry, not about bind.parse:
        // parsing in isolation would pass while the shipped path still reset every bind
        Bind.RegisterConverter();
        var path = Path.Combine(Path.GetTempPath(),
            "howtofish-modmenu-bindtests-" + Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            File.WriteAllText(path, "[Aimbot]\nAimKey = LeftAlt\nSilentShotKey = Mouse.Forward\n");
            var file = new ConfigFile(path, false);

            var aimKey = new Setting<Bind>("AimKey", Bind.FromKey(Key.C), "d", SettingKind.Hotkey);
            var shotKey = new Setting<Bind>("SilentShotKey", Bind.None, "d", SettingKind.Hotkey);
            aimKey.Bind(file, "Aimbot");
            shotKey.Bind(file, "Aimbot");

            // both differ from their defaults, so a value that did not come off disk cannot pass
            Assert.Equal(Bind.FromKey(Key.LeftAlt), aimKey.Value);
            Assert.Equal(Bind.FromMouse(MouseButton.Forward), shotKey.Value);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void RegisteringTheConverterTwiceIsHarmless()
    {
        // xunit shares one process across test classes, so this may run after another test has
        // already registered it; a second add must not throw or displace the first
        Bind.RegisterConverter();
        Bind.RegisterConverter();
        Assert.True(TomlTypeConverter.CanConvert(typeof(Bind)));
    }
}
