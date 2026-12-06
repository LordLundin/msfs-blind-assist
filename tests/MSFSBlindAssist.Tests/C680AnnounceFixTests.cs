using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The fixes from the live check of the lights and readouts announce (C680-FINDINGS/live-check-announce-2026-12-06.md,
/// announce-fixes.md): each test names the live-check item it pins.
/// </summary>
public class C680AnnounceFixTests
{
    private static readonly SkywardC680Definition Def = new();
    private static readonly Dictionary<string, SimVarDefinition> Vars = Def.GetVariables();

    // ---- 1-3: a touchscreen read-back covers a settled value only when it said that value ([C680-45])

    [Theory]
    [InlineData("STBY 118.305", "118.305")]           // a COM knob turn: the window said the new standby
    [InlineData("118.280", "118.280")]
    [InlineData("Squawk 4521", "4521")]
    [InlineData("BARO 1020 HPA", "1020")]
    [InlineData("STBY 118.300.", "118.300")]          // a sentence's full stop is not a decimal
    public void AReadBackThatSaidTheValueCoversIt(string readBack, string settled)
        => Assert.True(SkywardC680Definition.ReadBackSaid(readBack, settled));

    [Theory]
    [InlineData("COM1 Freq, push 1–2, hold swap, hold", "118.280")]   // 5b: the hold names the knob, not the swap
    [InlineData("COM1 Freq, push 1–2, hold swap, hold", "121.500")]
    [InlineData("PFD Home", "118.300")]                                // 5c: Enter on the typed standby
    [InlineData("Initialization", "4521")]                             // 7b: Enter on the typed squawk
    [InlineData("STBY 118.30", "118.300")]                             // another value that starts alike
    [InlineData("STBY 118.3005", "118.300")]
    [InlineData("14521", "4521")]
    [InlineData("", "4521")]
    public void AReadBackThatDidNotSayTheValueLeavesItToTheSettle(string readBack, string settled)
        => Assert.False(SkywardC680Definition.ReadBackSaid(readBack, settled));

    // ---- 4: both PFDs on their FMS share the GPS course: said once, naming neither side

    [Fact]
    public void BothCoursesMovingToOneValueAreSaidOnce()
    {
        var merged = SkywardC680Definition.MergeSharedCourse(new[] { ("C680_TRIM_AIL", "0.1"), ("C680_CRS2", "009"), ("C680_CRS1", "009") });
        Assert.Equal(new[] { ("C680_TRIM_AIL", "0.1"), ("C680_CRS_BOTH", "009") }, merged);
        Assert.Equal("Both PFD Courses: 009",
            SkywardC680Definition.ComposeSettled(merged.Skip(1), _ => true, k => k == "C680_CRS_BOTH" ? "Both PFD Courses" : Vars[k].DisplayName));
    }

    [Theory]
    [InlineData("009", "120")]   // each PFD on its own NAV: each says its own course
    public void CoursesThatDifferStayApart(string left, string right)
        => Assert.Equal(2, SkywardC680Definition.MergeSharedCourse(new[] { ("C680_CRS1", left), ("C680_CRS2", right) }).Count);

    [Fact]
    public void OneCourseAloneKeepsItsSide()
        => Assert.Equal(("C680_CRS2", "045"), Assert.Single(SkywardC680Definition.MergeSharedCourse(new[] { ("C680_CRS2", "045") })));
}
