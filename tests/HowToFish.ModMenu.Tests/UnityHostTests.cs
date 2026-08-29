using System.Security;
using UnityEngine;
using Xunit;

namespace HowToFish.ModMenu.Tests;

public class UnityHostTests
{
    [Fact]
    public void ManagedValueMathRunsOutsideAPlayer()
    {
        Assert.Equal(5f, new Vector3(3f, 4f, 0f).magnitude, 5);
        Assert.Equal(2f, Vector2.ClampMagnitude(new Vector2(10f, 0f), 2f).magnitude, 5);
        Assert.Equal(90f, Mathf.Atan2(1f, 0f) * Mathf.Rad2Deg, 4);
        Assert.Equal(-90f, Mathf.Asin(-1f) * Mathf.Rad2Deg, 4);
        Assert.Equal(0f, Mathf.Acos(1f), 5);
        Assert.Equal(1f, Mathf.Sin(Mathf.PI / 2f), 5);
        Assert.Equal(0f, Mathf.Cos(Mathf.PI / 2f), 5);
        Assert.Equal(1f, Mathf.Exp(0f), 5);
        Assert.Equal(-20f, Mathf.DeltaAngle(10f, 350f), 4);
    }

    [Fact]
    public void NativeBackedQuaternionMembersThrow()
    {
        // this is why aimmath exists: the two conversions aim code wants most are ecalls
        Assert.Throws<SecurityException>(() => Quaternion.Euler(10f, 20f, 30f));
        Assert.Throws<SecurityException>(() => Quaternion.LookRotation(Vector3.forward));
        // and this is why silentaim.redirect is rodrigues by hand rather than one call
        Assert.Throws<SecurityException>(() => Quaternion.FromToRotation(Vector3.forward, Vector3.up));
    }
}
