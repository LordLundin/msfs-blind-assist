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

    // ---- 5: the standby baro in the unit the standby shows, and a click the display does not show says "pressed"

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    [InlineData("en-US")]
    public void TheStandbyBaroReadsAsTheStandbyDrawsIt(string culture)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            Assert.Equal("1015 hPa", SkywardC680Definition.StandbyBaroWords(1014.5, inHg: false));      // toFixed(0) rounds half up
            Assert.Equal("1014 hPa", SkywardC680Definition.StandbyBaroWords(1014.1875, inHg: false));
            Assert.Equal("29.92 inHg", SkywardC680Definition.StandbyBaroWords(1013.25, inHg: true));
            Assert.Equal("29.96 inHg", SkywardC680Definition.StandbyBaroWords(1014.5, inHg: true));
            var def = new SkywardC680Definition();
            def.SetLiveForTest(SkywardC680Definition.StandbyBaroUnitsKey, 1);
            Assert.Equal("29.92 inHg", def.SettledText("C680_SAI_BARO", 1013.25));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void TheStandbyBaroUnitsSpeakWithTheirOwnCtrlMRow()
    {
        var units = Vars[SkywardC680Definition.StandbyBaroUnitsKey];
        Assert.Equal("SW_SOV_GH3900_QNH", units.Name);
        Assert.True(units.IsAnnounced && units.UpdateFrequency == UpdateFrequency.Continuous);
    }

    [Fact]
    public void AStandbyClickTheDisplayDoesNotShowSaysPressed()
    {
        // The live sequence (10a): 1014.5 said as "1015 hPa"; the next click to 1014.8125 still reads "1015 hPa".
        var settle = new C680Settle();
        var await_ = new C680PressAwait();
        settle.Stage("C680_SAI_BARO", "1014 hPa", 0);                                  // baseline
        await_.Await("C680_SAI_BARO", "Standby Knob, one step right pressed");
        settle.Stage("C680_SAI_BARO", "1015 hPa", 500);
        Assert.Null(await_.Delivered("C680_SAI_BARO", settle.IsPending("C680_SAI_BARO")));   // the settle will say it
        settle.Flush(2000);
        await_.Await("C680_SAI_BARO", "Standby Knob, one step right pressed");
        settle.Stage("C680_SAI_BARO", "1015 hPa", 3000);                               // moved, same words
        Assert.Equal("Standby Knob, one step right pressed", await_.Delivered("C680_SAI_BARO", settle.IsPending("C680_SAI_BARO")));
        Assert.Null(await_.Delivered("C680_SAI_BARO", false));                         // said once
    }

    [Fact]
    public void APressWithNoDeliverySaysPressedOnceAtItsDeadline()
    {
        var await_ = new C680PressAwait();
        long first = await_.Await("C680_CRS1", "Left COURSE Knob Push (sync) pressed");
        long second = await_.Await("C680_CRS1", "Left COURSE Knob Push (sync) pressed");   // a burst waits as one
        Assert.Null(await_.Expire("C680_CRS1", first));
        Assert.Equal("Left COURSE Knob Push (sync) pressed", await_.Expire("C680_CRS1", second));
        Assert.Null(await_.Expire("C680_CRS1", second));
    }

    // ---- 7: a fire light's Lit after a cycle the CAS voiced is said when the CAS cannot say it

    [Fact]
    public void TheLiveFireTestSequenceSaysLitAndOutWithTheCasOff()
    {
        var voice = new C680CasLampVoice();
        const string L = "C680_FIRE_L_LIT";
        Assert.Empty(voice.Deliver(L, false, C680CasView.Shows));                 // the first reading, Out
        // 21a: Engine Fire test with the CAS reading: the CAS line is the one voice.
        Assert.Empty(voice.Deliver(L, true, C680CasView.Shows));
        Assert.Empty(voice.Deliver(L, false, C680CasView.Shows));
        // 21b: Ctrl+E off, the same test: the light says Lit (it was lost) and Out.
        Assert.Equal(new[] { true }, voice.Deliver(L, true, C680CasView.CannotSpeak));
        Assert.Equal(new[] { false }, voice.Deliver(L, false, C680CasView.CannotSpeak));
        // An unchanged delivery says nothing.
        Assert.Empty(voice.Deliver(L, false, C680CasView.CannotSpeak));
    }

    [Fact]
    public void TheVoiceThatSaidLitSaysOut()
    {
        var voice = new C680CasLampVoice();
        Assert.Equal(new[] { true }, voice.Deliver("K", true, C680CasView.CannotSpeak));   // Ctrl+E off at Lit
        Assert.Equal(new[] { false }, voice.Deliver("K", false, C680CasView.Shows));       // back on at Out: the light said Lit, it says Out
        Assert.Empty(voice.Deliver("K", true, C680CasView.Shows));
        Assert.Equal(new[] { false }, voice.Deliver("K", false, C680CasView.CannotSpeak)); // the CAS cannot say the clear now
    }

    [Fact]
    public void ACasVoicedLightNeverTakesTheGenericPath()
    {
        // The generic path's baseline is the bug: the definition must consume every update of these lights.
        // No CAS monitor in the suite: the CAS cannot speak, so the light says both, in its row's words.
        foreach (var key in SkywardC680Definition.CasVoicedLampKeys.Keys)
        {
            var def = new SkywardC680Definition();
            var speech = new SpeechCapture();
            Assert.True(def.ProcessSimVarUpdate(key, 1, speech), $"{key} fell through to the generic path");
            Assert.True(def.ProcessSimVarUpdate(key, 0, speech));
            Assert.Equal(new[] { $"{Vars[key].DisplayName}: Lit", $"{Vars[key].DisplayName}: Out" }, speech.All);
        }
    }

    [Fact]
    public void OneCourseAloneKeepsItsSide()
        => Assert.Equal(("C680_CRS2", "045"), Assert.Single(SkywardC680Definition.MergeSharedCourse(new[] { ("C680_CRS2", "045") })));
}
