using HowToFish.ModMenu.Aim;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class VelocitySmootherTests
{
    private const float Rate = 10f;   // a 0.1 s time constant

    [Fact]
    public void FirstSampleIsAdoptedWithoutRampIn()
    {
        var smoother = new VelocitySmoother();
        var value = smoother.Step(new Vector3(7f, 0f, 0f), 0.016f, Rate);
        Assert.Equal(7f, value.x, 5);
        Assert.Equal(7f, smoother.Value.x, 5);
    }

    [Fact]
    public void IsFrameRateIndependent()
    {
        // the input only changes at fixedupdate cadence, so smoothing must not depend on how many
        // render frames happen to fall between two physics ticks
        var single = new VelocitySmoother();
        single.Step(Vector3.zero, 0.016f, Rate);
        var a = single.Step(new Vector3(10f, 0f, 0f), 0.016f, Rate);

        var doubled = new VelocitySmoother();
        doubled.Step(Vector3.zero, 0.008f, Rate);
        doubled.Step(new Vector3(10f, 0f, 0f), 0.008f, Rate);
        var b = doubled.Step(new Vector3(10f, 0f, 0f), 0.008f, Rate);

        Assert.Equal(a.x, b.x, 5);
    }

    [Fact]
    public void StepResponseReachesOneMinusOneOverEAtTheTimeConstant()
    {
        var smoother = new VelocitySmoother();
        smoother.Step(Vector3.zero, 0.01f, Rate);
        const float step = 0.001f;
        var elapsed = 0f;
        while (elapsed < 1f / Rate - step * 0.5f)
        {
            smoother.Step(Vector3.one, step, Rate);
            elapsed += step;
        }
        Assert.Equal(1f - Mathf.Exp(-1f), smoother.Value.x, 4);
    }

    [Fact]
    public void ResetRestoresTheUnprimedState()
    {
        var smoother = new VelocitySmoother();
        smoother.Step(new Vector3(9f, 0f, 0f), 0.016f, Rate);
        smoother.Reset();
        Assert.Equal(Vector3.zero, smoother.Value);
        Assert.Equal(4f, smoother.Step(new Vector3(4f, 0f, 0f), 0.016f, Rate).x, 5);
    }

    [Fact]
    public void DegenerateArgumentsHoldTheLastValue()
    {
        var smoother = new VelocitySmoother();
        smoother.Step(new Vector3(3f, 0f, 0f), 0.016f, Rate);
        Assert.Equal(3f, smoother.Step(new Vector3(99f, 0f, 0f), 0f, Rate).x, 5);
        Assert.Equal(3f, smoother.Step(new Vector3(99f, 0f, 0f), 0.016f, 0f).x, 5);
    }
}
