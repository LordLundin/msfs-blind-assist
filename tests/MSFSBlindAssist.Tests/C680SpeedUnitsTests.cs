using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Hotkeys;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Speed Units (owner, 2026-12-10, after the Fenix's SPD/MACH): a button that flips the autopilot's knots/Mach flag, its
/// row the confirmation, a line when the aircraft did not change them (inert on the ground); and a typed speed taken
/// only in the units in use, never switched for the pilot.
/// </summary>
public class C680SpeedUnitsTests
{
    private static readonly SkywardC680Definition Def = new();

    [Fact]
    public void TheButtonFlipsTheFlagFromItsOwnStateByTheStockOnAndOffEvents()
    {
        foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
            Assert.Equal("(A:AUTOPILOT MANAGED SPEED IN MACH, Bool) if{ (>K:AP_MANAGED_SPEED_IN_MACH_OFF) } els{ (>K:AP_MANAGED_SPEED_IN_MACH_ON) }",
                C680Commands.For(SkywardC680Definition.SpeedUnitsKey, 1, sim).Single().Code);
    }

    [Fact]
    public void TheButtonIsOnTheAutopilotPanelAndInTheSpeedWindowAndItsRowSpeaks()
    {
        var vars = Def.GetVariables();
        Assert.True(vars[SkywardC680Definition.SpeedUnitsKey].RenderAsButton);
        Assert.True(vars[SkywardC680Definition.SpeedUnitsRowKey].IsAnnounced);
        Assert.Contains(SkywardC680Definition.SpeedUnitsKey, Def.GetPanelControls().Values.SelectMany(p => p));
        var button = C680ModeButtons.ForTargetWindow(HotkeyAction.FCUSetSpeed).Single(b => b.Key == SkywardC680Definition.SpeedUnitsKey);
        Assert.Equal(SkywardC680Definition.SpeedUnitsRowKey, button.StateRow);
        Assert.False(button.Toggle);
        // CORE-7: the press says nothing of its own while the row speaks the change.
        Assert.Null(Def.PressConfirmation(SkywardC680Definition.SpeedUnitsKey, 1, _ => true));
    }

    [Theory]
    [InlineData(250, false, null)]
    [InlineData(0.78, true, null)]
    [InlineData(250, null, null)]       // units unread: either range is taken
    [InlineData(0.78, null, null)]
    [InlineData(250, true, "Speed units are Mach: enter a Mach number, 0.30 to 0.80 Mach, or change Speed Units first")]
    [InlineData(0.78, false, "Speed units are knots: enter 100 to 305 knots, or change Speed Units first")]
    [InlineData(400, false, "Enter 100 to 305 knots")]
    [InlineData(50, false, "Enter 100 to 305 knots")]
    [InlineData(0.9, true, "Enter 0.30 to 0.80 Mach")]
    [InlineData(0.1, true, "Enter 0.30 to 0.80 Mach")]
    [InlineData(400, null, "Enter 100 to 305 knots or 0.30 to 0.80 Mach")]
    [InlineData(double.NaN, true, "Enter 0.30 to 0.80 Mach")]
    public void ATypedSpeedIsTakenOnlyInTheUnitsInUseAndInRange(double typed, bool? unitsMach, string? refusal)
    {
        foreach (string culture in new[] { "de-DE", "sv-SE" })
            Assert.Equal(refusal, TestCulture.Run(culture, () => SkywardC680Definition.SpeedEntryRefusal(typed, unitsMach)));
    }

    [Theory]
    [InlineData(0.0, 1.0, true, null)]   // changed: the row said it
    [InlineData(1.0, 0.0, false, null)]
    [InlineData(0.0, 0.0, true, "Speed units did not change: still knots. The aircraft changes them only in flight")]
    [InlineData(1.0, 1.0, false, "Speed units did not change: still Mach")]
    [InlineData(null, 0.0, true, null)]  // unread: nothing to judge
    public void APressTheAircraftDidNotTakeSaysSo(double? before, double? after, bool? onGround, string? line)
        => Assert.Equal(line, SkywardC680Definition.SpeedUnitsUnchangedLine(before, after, onGround));
}
