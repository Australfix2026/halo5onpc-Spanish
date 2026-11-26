using H5SoloLauncher.Services;
using Xunit;

namespace H5SoloLauncher.Tests;

/// <summary>"Arreglo de teclas" (H5-024): left Alt becomes left Ctrl only for Forge, and only Shift/Alt are ever logged.</summary>
public sealed class KeyFixTests
{
    [Fact]
    public void LeftAltBecomesLeftControlOnlyWhileForgeIsInFront()
    {
        var remap = new KeyRemap();
        Assert.Equal((KeyRemap.Action.Swallow, KeyRemap.LeftControl), remap.Decide(KeyRemap.LeftAlt, down: true, injected: false, forgeInFront: true));
        Assert.Equal((KeyRemap.Action.Swallow, KeyRemap.LeftControl), remap.Decide(KeyRemap.LeftAlt, down: false, injected: false, forgeInFront: true));
        Assert.Equal((KeyRemap.Action.Pass, 0), remap.Decide(KeyRemap.LeftAlt, down: true, injected: false, forgeInFront: false));
        Assert.Equal((KeyRemap.Action.Pass, 0), remap.Decide(KeyRemap.LeftAlt, down: false, injected: false, forgeInFront: false));
    }

    [Fact]
    public void AReleaseAfterForgeLosesTheFrontStillReleasesControl()
    {
        var remap = new KeyRemap();
        remap.Decide(KeyRemap.LeftAlt, true, false, true);
        Assert.Equal((KeyRemap.Action.Swallow, KeyRemap.LeftControl), remap.Decide(KeyRemap.LeftAlt, true, false, false)); // held: Windows repeats
        Assert.Equal((KeyRemap.Action.Swallow, KeyRemap.LeftControl), remap.Decide(KeyRemap.LeftAlt, false, false, false));
        Assert.Equal((KeyRemap.Action.Pass, 0), remap.Decide(KeyRemap.LeftAlt, false, false, false));
    }

    [Fact]
    public void OtherKeysAndInjectedEventsPassUntouched()
    {
        var remap = new KeyRemap();
        foreach (var key in new[] { KeyRemap.LeftShift, KeyRemap.RightShift, KeyRemap.LeftControl, 0xA5 /* right Alt */, 0x43 /* C */ })
            Assert.Equal((KeyRemap.Action.Pass, 0), remap.Decide(key, true, false, true));
        Assert.Equal((KeyRemap.Action.Pass, 0), remap.Decide(KeyRemap.LeftAlt, true, injected: true, forgeInFront: true));
    }

    [Fact]
    public void ShiftHeldBeforeMovingIsPressedAgainWhenMovementStarts()
    {
        var remap = new KeyRemap();
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.LeftShift, true, false, true));
        Assert.Equal((KeyRemap.LeftShift, "mover"), remap.RefreshShift(KeyRemap.W, true, false, true));
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.W, true, false, true)); // key repeat
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.LeftShift, true, injected: true, forgeInFront: true)); // our own press
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.W, false, false, true));
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.LeftShift, false, false, true));
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.W, true, false, true)); // moving without Shift: nothing
    }

    [Fact]
    public void ShiftPressedWhileMovingIsLeftAloneAndFocusReturnRefreshesIt()
    {
        var remap = new KeyRemap();
        remap.RefreshShift(KeyRemap.W, true, false, true);
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.RightShift, true, false, true)); // the normal case already works
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.D, true, false, false));          // Forge not in front
        Assert.Equal((KeyRemap.RightShift, "foco"), remap.RefreshShift(KeyRemap.D, true, false, true));
        Assert.Equal((0, ""), remap.RefreshShift(KeyRemap.A, false, false, true));
    }

    [Fact]
    public void OnlyShiftAndAltAreLogged()
    {
        var when = new DateTime(2026, 11, 26, 1, 1, 44, 120);
        Assert.Equal("01:01:44.120 shift-izq baja forge=1", KeyRemap.LogLine(KeyRemap.LeftShift, true, false, true, when));
        Assert.Equal("01:01:44.120 shift-der sube forge=0", KeyRemap.LogLine(KeyRemap.RightShift, false, false, false, when));
        Assert.Equal("01:01:44.120 alt baja forge=1", KeyRemap.LogLine(KeyRemap.LeftAlt, true, false, true, when));
        Assert.Equal("01:01:44.120 mover-w baja", KeyRemap.LogLine(KeyRemap.W, true, false, true, when));
        Assert.Null(KeyRemap.LogLine(KeyRemap.W, true, false, false, when)); // movement only while Forge is in front
        Assert.Null(KeyRemap.LogLine(0x45 /* E */, true, false, true, when));
        Assert.Null(KeyRemap.LogLine(0x31 /* 1 */, true, false, true, when));
        Assert.Null(KeyRemap.LogLine(KeyRemap.LeftShift, true, injected: true, forgeInFront: true, when));
    }
}
