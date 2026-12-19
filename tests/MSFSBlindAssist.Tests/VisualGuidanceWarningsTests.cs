using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Visual guidance's warnings of 2026-12-13 (the C680 at KJFK 13L dived to 251 ft above the ground 16 nm out with
/// nothing said): the EGPWS envelopes, how often each is said, "Too low" while vectoring, the radio heights, and what
/// F says about them.
/// </summary>
public class VisualGuidanceWarningsTests
{
    // Honeywell MK V/VII Mode 1, outer boundary read off the pilot guide's graph: 1,000 fpm at the ground, 4,700 at 2,450 ft.
    [Theory]
    [InlineData(0, 1000)]
    [InlineData(2450, 4700)]
    [InlineData(1225, 2850)]
    public void Sink_rate_boundary(double heightFt, double fpm)
        => Assert.Equal(fpm, VisualGuidanceGroundProximity.SinkRateLimitFpm(heightFt), 1);

    [Fact]
    public void No_sink_rate_above_its_top_or_without_a_height()
    {
        Assert.Equal(double.PositiveInfinity, VisualGuidanceGroundProximity.SinkRateLimitFpm(2451));
        Assert.Equal(double.PositiveInfinity, VisualGuidanceGroundProximity.SinkRateLimitFpm(double.NaN));
    }

    // The terrain clearance floor: rising to 400 ft at 4 nm, 400 to 12 nm, 700 from 15 nm.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 200)]
    [InlineData(4, 400)]
    [InlineData(10, 400)]
    [InlineData(13.5, 550)]
    [InlineData(16, 700)]
    public void Terrain_floor(double nm, double ft)
        => Assert.Equal(ft, VisualGuidanceGroundProximity.TerrainFloorFt(nm), 1);

    // A 3° path is above the floor at every distance, the stable gates included: no warning on a normal approach.
    [Fact]
    public void The_path_is_always_above_the_floor()
    {
        for (double nm = 0.1; nm <= 20; nm += 0.1)
            Assert.True(VisualGuidanceVertical.PathHeightFt(nm, 3.0, 0) > VisualGuidanceGroundProximity.TerrainFloorFt(nm), $"{nm:0.0} nm");
    }

    // Said on entering, again for each further 20% the height falls (at least 10 s after the last), armed again on leaving.
    [Fact]
    public void An_envelope_warning_repeats_only_as_the_height_falls_a_fifth()
    {
        var call = new VisualGuidanceEnvelopeCall();
        var t = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(call.Update(t, false, 1000));
        Assert.True(call.Update(t, true, 1000));
        Assert.False(call.Update(t.AddSeconds(11), true, 900));
        Assert.False(call.Update(t.AddSeconds(12), true, 801));
        Assert.True(call.Update(t.AddSeconds(13), true, 800));
        Assert.False(call.Update(t.AddSeconds(14), true, 640));   // a fifth lower, but 1 s after
        Assert.True(call.Update(t.AddSeconds(23), true, 640));
        Assert.False(call.Update(t.AddSeconds(24), false, 640));
        Assert.True(call.Update(t.AddSeconds(24.1), true, 640));
    }

    // Over the runway the floor is 0: a jet diving onto it from high is "Sink rate", never "Too low, terrain".
    [Theory]
    [InlineData(-0.5, 0.01, 0.5, 2.0, 0.01)]
    [InlineData(0.5, 0.01, 0.5, 2.0, 0.5)]
    [InlineData(-2.5, 0.0, 2.5, 2.0, 2.5)]
    [InlineData(-0.5, 0.8, 0.94, 2.0, 0.94)]
    public void The_floor_is_measured_from_the_runway(double along, double cross, double toThreshold, double length, double expected)
        => Assert.Equal(expected, VisualGuidanceGroundProximity.FloorDistanceNm(along, cross, toThreshold, length), 3);

    // "Too low": once, once more 10 s later, again a margin lower, armed again back within 80% of the margin.
    [Fact]
    public void Too_low_is_said_again_a_margin_lower()
    {
        var call = new VisualGuidanceTooLowCall();
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(call.Update(t0, -500, 400, false));
        Assert.False(call.Update(t0.AddSeconds(1), -600, 400, false));
        Assert.True(call.Update(t0.AddSeconds(10), -650, 400, false));    // the 10 s repeat
        Assert.False(call.Update(t0.AddSeconds(11), -1100, 400, false));   // 400 lower, but 1 s after
        Assert.True(call.Update(t0.AddSeconds(20), -1100, 400, false));    // 400 lower than when last said, 10 s on
        Assert.False(call.Update(t0.AddSeconds(31), -1200, 400, false));
        Assert.False(call.Update(t0.AddSeconds(32), -300, 400, false));    // back within 80%: armed again
        Assert.True(call.Update(t0.AddSeconds(33), -450, 400, false));
    }

    // The KJFK 13L dive, vectoring: from 3,000 ft 16 nm out (already low against the floor) diving at 6,000 fpm. "Too low"
    // comes again as it goes a margin lower, "Sink rate" inside Mode 1, then "Too low, terrain" under 700 ft; each before
    // 1,000 ft above the ground but the floor's.
    [Fact]
    public void A_dive_far_out_is_warned()
    {
        var lines = new List<string>();
        var rig = new VisualGuidanceTestRig(record: lines.Add);
        // 16 nm out, 1.5 nm beside final, flying parallel inbound: vectoring. The path there is about 5,150 ft.
        rig.Place(16, 1.5, 0, vsFpm: 0, altOffsetFt: -2150, pitchDeg: 2.0);
        rig.UpdateAt(0);
        rig.FlyFor(3, 30, _ => rig.Place(16, 1.5, 0, vsFpm: 0, altOffsetFt: -2150, pitchDeg: 2.0));
        Assert.Equal("Vectoring", rig.Phase);
        double start = rig.Now;
        rig.FlyFor(25, 30, t =>
        {
            double h = Math.Max(500, 3000 - (t - start) * 100);   // 6,000 fpm down to 500 ft
            rig.Place(16, 1.5, 0, vsFpm: h > 500 ? -6000 : 0, altOffsetFt: h - 5150, pitchDeg: -10);
        });
        var said = Spoken(lines);
        Assert.Contains(said, s => s.StartsWith("Too low, ", StringComparison.Ordinal) && s.EndsWith("feet below the path", StringComparison.Ordinal));
        Assert.True(said.Count(s => s.EndsWith("feet below the path", StringComparison.Ordinal)) >= 2, string.Join(" | ", said));
        Assert.Contains("Sink rate", said);
        Assert.Contains("Too low, terrain", said);
        // No flood: each warning at most every 10 s (25 s of dive).
        Assert.True(said.Count(s => s == "Sink rate") <= 3, string.Join(" | ", said));
        Assert.True(said.Count(s => s.StartsWith("Too low", StringComparison.Ordinal)) <= 4, string.Join(" | ", said));
    }

    // Vectored level 1,000 ft under the path, BA's planned descent's floor is 150 ft under it: nothing is said while the
    // aircraft stays within the "Too low" margin of the floor.
    [Fact]
    public void Level_under_the_path_within_the_margin_says_nothing()
    {
        var lines = new List<string>();
        var rig = new VisualGuidanceTestRig(record: lines.Add);
        // 10 nm out, 2 nm beside: the path at the straight-line distance about 3,300 ft; the floor 150 under it; the
        // margin about 540 ft. 500 ft under the path.
        rig.Place(10, 2, 0, vsFpm: 0, altOffsetFt: -450, pitchDeg: 2.0);
        rig.UpdateAt(0);
        rig.FlyFor(10, 30, _ => rig.Place(10, 2, 0, vsFpm: 0, altOffsetFt: -450, pitchDeg: 2.0));
        Assert.Equal("Vectoring", rig.Phase);
        Assert.DoesNotContain(Spoken(lines), s => s.StartsWith("Too low", StringComparison.Ordinal) || s == "Sink rate");
    }

    // The radio heights a profile names, coming down through each, once; none the aircraft was already below at the press.
    [Fact]
    public void Radio_heights_are_said_coming_down_through_each()
    {
        var lines = new List<string>();
        var profile = new VisualGuidanceProfile { RadioHeightCalloutsFt = new[] { 50, 30, 20, 10 } };
        var rig = new VisualGuidanceTestRig(record: lines.Add, profile: profile);
        rig.Place(0.5, 0, 0, altOffsetFt: 0);
        rig.UpdateAt(0);
        // Down from the path's height 0.5 nm out to 5 ft of wheel height over the threshold.
        double start = rig.Now;
        rig.FlyFor(12, 30, t =>
        {
            double wheel = Math.Max(5, 200 - (t - start) * 16);
            rig.Place(0.0, 0, 0, vsFpm: -742, altOffsetFt: wheel + 12 - 60);
        });
        var heights = Spoken(lines).Where(s => s is "50" or "30" or "20" or "10").ToList();
        Assert.Equal(new[] { "50", "30", "20", "10" }, heights);
    }

    [Fact]
    public void No_radio_heights_without_them_in_the_profile()
    {
        var lines = new List<string>();
        var rig = new VisualGuidanceTestRig(record: lines.Add);
        rig.Place(0.5, 0, 0);
        rig.UpdateAt(0);
        double start = rig.Now;
        rig.FlyFor(12, 30, t => rig.Place(0.0, 0, 0, vsFpm: -742, altOffsetFt: Math.Max(5, 200 - (t - start) * 16) + 12 - 60));
        Assert.DoesNotContain(Spoken(lines), s => s is "50" or "30" or "20" or "10");
    }

    // F says the warnings that hold now, culture-invariant (the comma in 2,150 under a German or Swedish PC).
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void F_says_the_warnings_that_hold(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var s = new VisualGuidanceStatus(VisualGuidanceReadoutPhase.OnFinal, 3.0, 0, -300, -800, 900,
                SinkRate: true, TooLowTerrain: true);
            Assert.EndsWith(" Sink rate. Too low, terrain.", VisualGuidanceStatusText.Compose(s));
            var v = new VisualGuidanceStatus(VisualGuidanceReadoutPhase.Vectoring, 14.2, 1.0, 0, 0, 2300, PathLowFt: -2150.4);
            Assert.EndsWith(" Too low, 2,150 feet below the path.", VisualGuidanceStatusText.Compose(v));
            var f = new VisualGuidanceStatus(VisualGuidanceReadoutPhase.Flare, 0, 0, 0, -150, 30, FlareAdvice: VisualGuidanceFlareAdvice.NoseDown);
            Assert.Equal("Flare, 30 feet. On the centreline. Target 150 down. Nose down.", VisualGuidanceStatusText.Compose(f));
            Assert.EndsWith(" Nose up.", VisualGuidanceStatusText.Compose(f with { FlareAdvice = VisualGuidanceFlareAdvice.NoseUp }));
        }
        finally { CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = saved; }
    }

    private static List<string> Spoken(List<string> recording)
        => recording.Where(l => l.StartsWith("VGREC say ", StringComparison.Ordinal))
            .Select(l => l[(l.IndexOf("text=", StringComparison.Ordinal) + 5)..]).ToList();
}
