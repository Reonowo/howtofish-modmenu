using HowToFish.ModMenu.UI.Logic;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class ThemeMathTests
{
    [Theory]
    [InlineData(0, 1, 6, 1)]
    [InlineData(4, 2, 6, 5)]   // clamps at the top instead of wrapping
    [InlineData(5, 1, 6, 5)]
    [InlineData(0, -1, 6, 0)]  // and at the bottom
    [InlineData(3, 0, 6, 3)]
    public void StepClampsInsteadOfWrapping(int index, int delta, int count, int expected)
        => Assert.Equal(expected, ThemeMath.Step(index, delta, count));

    [Fact]
    public void StepIsSafeOnAnEmptyRamp()
        => Assert.Equal(0, ThemeMath.Step(3, 1, 0));

    [Fact]
    public void HsvRoundTripsEveryMochaAccentHex()
    {
        // the eight offered accents, as literal floats so the test needs no colorutility parse
        var accents = new[]
        {
            new Color(0.537f, 0.706f, 0.980f, 1f),  // blue    #89b4fa
            new Color(0.796f, 0.651f, 0.969f, 1f),  // mauve   #cba6f7
            new Color(0.961f, 0.761f, 0.906f, 1f),  // pink    #f5c2e7
            new Color(0.651f, 0.890f, 0.631f, 1f),  // green   #a6e3a1
            new Color(0.980f, 0.702f, 0.529f, 1f),  // peach   #fab387
            new Color(0.580f, 0.886f, 0.835f, 1f),  // teal    #94e2d5
            new Color(0.455f, 0.780f, 0.925f, 1f),  // sapphire #74c7ec
            new Color(0.706f, 0.745f, 0.996f, 1f),  // lavender #b4befe
        };
        foreach (var original in accents)
        {
            ThemeMath.ToHsv(original, out var h, out var s, out var v);
            var round = ThemeMath.FromHsv(h, s, v, original.a);
            Assert.Equal(original.r, round.r, 4);
            Assert.Equal(original.g, round.g, 4);
            Assert.Equal(original.b, round.b, 4);
            Assert.Equal(original.a, round.a, 4);
        }
    }

    [Fact]
    public void HsvHandlesGreyAndBlackWithoutDividingByZero()
    {
        ThemeMath.ToHsv(new Color(0f, 0f, 0f, 1f), out var bh, out var bs, out var bv);
        Assert.Equal(0f, bh, 5);
        Assert.Equal(0f, bs, 5);
        Assert.Equal(0f, bv, 5);

        ThemeMath.ToHsv(new Color(0.5f, 0.5f, 0.5f, 1f), out _, out var greyS, out var greyV);
        Assert.Equal(0f, greyS, 5);
        Assert.Equal(0.5f, greyV, 5);
    }

    [Fact]
    public void ShadeMovesValueAndKeepsHueSaturationAndAlpha()
    {
        // v must have headroom on both sides of a +/-0.07 shift; the real blue accent's v (0.98)
        // does not, and clips into the ceiling covered on purpose by the saturates-at-the-ends test
        var blue = new Color(0.537f, 0.706f, 0.830f, 0.5f);
        ThemeMath.ToHsv(blue, out var h0, out var s0, out var v0);

        var lighter = ThemeMath.Shade(blue, 0.07f);
        ThemeMath.ToHsv(lighter, out var h1, out var s1, out var v1);
        Assert.Equal(h0, h1, 3);
        Assert.Equal(s0, s1, 3);
        Assert.Equal(v0 + 0.07f, v1, 3);
        Assert.Equal(0.5f, lighter.a, 5);

        var darker = ThemeMath.Shade(blue, -0.07f);
        ThemeMath.ToHsv(darker, out _, out _, out var v2);
        Assert.Equal(v0 - 0.07f, v2, 3);
    }

    [Fact]
    public void ShadeSaturatesRatherThanWrappingAtTheEnds()
    {
        // a near-white accent stepped up must not roll over to black
        var almostWhite = new Color(0.98f, 0.98f, 0.99f, 1f);
        var up = ThemeMath.Shade(almostWhite, 0.5f);
        Assert.True(up.r >= almostWhite.r && up.g >= almostWhite.g && up.b >= almostWhite.b);

        var down = ThemeMath.Shade(new Color(0.02f, 0.01f, 0.03f, 1f), -0.5f);
        Assert.Equal(0f, down.r, 5);
        Assert.Equal(0f, down.g, 5);
        Assert.Equal(0f, down.b, 5);
    }

    [Fact]
    public void FromHsvWrapsHueWithoutProducingAnOutOfRangeSector()
    {
        // hue 1.0 is hue 0.0; a naive (int)(h * 6) would index a seventh sector
        var atZero = ThemeMath.FromHsv(0f, 1f, 1f, 1f);
        var atOne = ThemeMath.FromHsv(1f, 1f, 1f, 1f);
        Assert.Equal(atZero.r, atOne.r, 5);
        Assert.Equal(atZero.g, atOne.g, 5);
        Assert.Equal(atZero.b, atOne.b, 5);
    }
}
