using HowToFish.ModMenu.UI.Logic;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class MenuSearchTests
{
    [Theory]
    [InlineData("Aim Height Offset", "aimheightoffset")]
    [InlineData("  Spaced  Out  ", "spacedout")]
    [InlineData("ALLCAPS", "allcaps")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeStripsSpacesAndLowercases(string input, string expected)
        => Assert.Equal(expected, MenuSearch.Normalize(input));

    [Fact]
    public void AnEmptyQueryMatchesEverything()
    {
        Assert.True(MenuSearch.Matches("Aimbot", string.Empty));
        Assert.True(MenuSearch.Matches("Aimbot", new[] { "Skill" }, string.Empty));
        Assert.True(MenuSearch.Matches("Aimbot", null));
    }

    [Fact]
    public void ASingleTextMatchIsASubstringOfTheNormalizedForm()
    {
        Assert.True(MenuSearch.Matches("Aim Height Offset", "height"));
        Assert.True(MenuSearch.Matches("Aim Height Offset", "heightoff"));  // spaces are gone on both sides
        Assert.False(MenuSearch.Matches("Aim Height Offset", "zoom"));
        Assert.False(MenuSearch.Matches(null, "zoom"));
    }

    [Fact]
    public void AFeatureMatchesOnItsNameOrOnAnySettingKey()
    {
        var keys = new[] { "Skill", "Aim Height Offset", "Target Players" };
        Assert.True(MenuSearch.Matches("Aimbot", keys, "aimbot"));   // the name
        Assert.True(MenuSearch.Matches("Aimbot", keys, "players"));  // a key
        Assert.False(MenuSearch.Matches("Aimbot", keys, "cooldown"));
    }

    [Fact]
    public void ANullOrEmptyKeyListStillMatchesOnTheName()
    {
        Assert.True(MenuSearch.Matches("Zoom", null, "zoom"));
        Assert.False(MenuSearch.Matches("Zoom", null, "fov"));
        Assert.True(MenuSearch.Matches("Zoom", new string[0], "zo"));
    }

    [Fact]
    public void ANullKeyInsideTheListIsSkippedRatherThanThrowing()
    {
        var keys = new[] { null, "ZoomFov" };
        Assert.True(MenuSearch.Matches("Zoom", keys, "fov"));
    }
}
