using HowToFish.ModMenu.UI.Logic;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class WindowMathTests
{
    [Fact]
    public void AnOnScreenRectIsLeftAlone()
    {
        var rect = new Rect(120f, 120f, 760f, 540f);
        Assert.Equal(rect, WindowMath.ClampToScreen(rect, 1920f, 1080f));
    }

    [Fact]
    public void ClampPullsAnOffScreenRectBackInside()
    {
        var clamped = WindowMath.ClampToScreen(new Rect(1800f, 900f, 760f, 540f), 1920f, 1080f);
        Assert.Equal(1160f, clamped.x, 3);   // 1920 - 760
        Assert.Equal(540f, clamped.y, 3);    // 1080 - 540
        Assert.Equal(760f, clamped.width, 3);
        Assert.Equal(540f, clamped.height, 3);
    }

    [Fact]
    public void ClampShrinksARectLargerThanTheScreen()
    {
        // window size is persisted now, so a resolution drop between sessions can load a window
        // that no longer fits; moving it alone would leave it unusable
        var clamped = WindowMath.ClampToScreen(new Rect(0f, 0f, 2560f, 1440f), 1280f, 720f);
        Assert.Equal(1280f, clamped.width, 3);
        Assert.Equal(720f, clamped.height, 3);
        Assert.Equal(0f, clamped.x, 3);
        Assert.Equal(0f, clamped.y, 3);
    }

    [Fact]
    public void ClampNeverProducesANegativePosition()
    {
        var clamped = WindowMath.ClampToScreen(new Rect(-50f, -50f, 300f, 200f), 640f, 480f);
        Assert.Equal(0f, clamped.x, 3);
        Assert.Equal(0f, clamped.y, 3);
    }

    [Fact]
    public void ResizeGrowsFromTheBottomRightAndKeepsThePosition()
    {
        var resized = WindowMath.Resize(new Rect(100f, 100f, 600f, 400f), new Vector2(40f, 25f),
            560f, 360f, 1920f, 1080f);
        Assert.Equal(100f, resized.x, 3);
        Assert.Equal(100f, resized.y, 3);
        Assert.Equal(640f, resized.width, 3);
        Assert.Equal(425f, resized.height, 3);
    }

    [Fact]
    public void ResizeStopsAtTheMinimum()
    {
        var resized = WindowMath.Resize(new Rect(100f, 100f, 600f, 400f), new Vector2(-400f, -400f),
            560f, 360f, 1920f, 1080f);
        Assert.Equal(560f, resized.width, 3);
        Assert.Equal(360f, resized.height, 3);
    }

    [Fact]
    public void ResizeStopsAtTheScreenEdgeRatherThanRunningOff()
    {
        var resized = WindowMath.Resize(new Rect(1000f, 600f, 600f, 400f), new Vector2(999f, 999f),
            560f, 360f, 1920f, 1080f);
        Assert.Equal(920f, resized.width, 3);   // 1920 - 1000
        Assert.Equal(480f, resized.height, 3);  // 1080 - 600
    }

    [Fact]
    public void TheMinimumWinsOverTheScreenEdgeWhenTheyConflict()
    {
        // at scale 1.75 the minimum is 980x630; a window pinned near the right edge of a small
        // screen cannot satisfy both, and a zero-width slider track is worse than an overhang
        var resized = WindowMath.Resize(new Rect(900f, 500f, 560f, 360f), new Vector2(-100f, -100f),
            980f, 630f, 1280f, 720f);
        Assert.Equal(980f, resized.width, 3);
        Assert.Equal(630f, resized.height, 3);
    }
}
