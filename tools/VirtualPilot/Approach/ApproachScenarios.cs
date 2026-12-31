using System.Globalization;
using MSFSBlindAssist.Aircraft;

namespace VirtualPilot.Approach;

/// <summary>
/// One simulated approach. Headings and wind directions are relative to the runway's true course;
/// cross is + right of the extended centreline facing the runway; the height offset is from the
/// 3° path's height at the start (<see cref="ApproachRunways.PathMslFt"/>). With
/// <paramref name="SensorNoise"/>, visual guidance reads its inputs through <see cref="ApproachSensorNoise"/>.
/// With <paramref name="GustBankDeg"/> above 0, gusts knock the aircraft that many degrees left,
/// right and left (<see cref="ApproachRunner.GustAtS"/>); with <paramref name="BankBySpeech"/> the
/// pilot steers the bank by the callouts alone (<see cref="TonePilot"/>). <paramref name="StartBankDeg"/>
/// (right positive) starts the aircraft banked; <paramref name="Turns"/> script a pilot obeying ATC
/// (<see cref="ApproachScriptedTurns"/>); <paramref name="StartLevel"/> starts a course-parallel start
/// level instead of on the glide path's angle. <paramref name="Descent"/> scripts a pilot obeying ATC's
/// "descend and maintain" (<see cref="ApproachVerticalScript"/>), and the run starts on its descent.
/// <paramref name="Slowing"/> slows the aircraft from <paramref name="TasKt"/> through the approach
/// (<see cref="ApproachSlowing"/>); without it the speed is held to touchdown.
/// <paramref name="GroundBelowFt"/> puts the sim's ground that far under the threshold's navdata elevation
/// (<see cref="ApproachAircraft.GroundBelowThresholdFt"/>). With <paramref name="BounceGroundS"/> the first wheel
/// contact is a bounce: the wheels stay on the runway that long, then the aircraft leaves it climbing at
/// <see cref="ApproachRunner.BounceClimbDeg"/> and the pilot follows the tones down again; the second contact
/// stays down, and the run ends when visual guidance switches itself off (<c>vgOff</c>).
/// <paramref name="ProfileOverride"/> flies an aircraft definition's own profile in place of the default.
/// With <paramref name="FlarePullDeg"/> the pilot, at the flare's start, pulls to that pitch and holds it
/// <paramref name="FlarePullS"/> seconds whatever the tones say, then follows them again: a balloon (the C680 at KJFK 13L,
/// 2026-12-13, pulled to 7°). With <paramref name="EarPilot"/> the pilot flies the pitch by what the one tone conveys
/// (<see cref="TonePilot"/>, the ear pilot), not by the cue's number. With <paramref name="DescentEndsAtFlare"/> a scripted
/// descent that never levels (a fast final) ends when the flare starts. <paramref name="WeightFactor"/>,
/// <paramref name="TasPerIas"/> and <paramref name="GustIasKt"/> are the DA40's (<see cref="Da40Model"/>); with
/// <paramref name="IdleAtWheelFt"/> the power goes at that wheel height ("reduce power over the threshold"), not at the
/// flare's start, and with <paramref name="IdleLateS"/> that long after it (+∞: the approach power stays on).
/// </summary>
sealed record ApproachScenario(string Name, ApproachRunway Runway, ApproachAircraftKind Kind, double AlongNm, double CrossNm,
    double HeadingRelDeg, double HeightOffsetFt, double WindFromRelDeg, double WindKt, int Fps, double ReactionDelayS,
    double? PitchStepAtS, double? TasKt, bool SensorNoise = false, double GustBankDeg = 0, bool BankBySpeech = false,
    double StartBankDeg = 0, IReadOnlyList<(double AtS, double ToRelHeadingDeg)>? Turns = null, bool StartLevel = false,
    ApproachVerticalScript? Descent = null, ApproachSlowing? Slowing = null, double GroundBelowFt = 0,
    double? BounceGroundS = null, VisualGuidanceProfile? ProfileOverride = null, double? FlarePullDeg = null, double FlarePullS = 0,
    bool EarPilot = false, bool DescentEndsAtFlare = false, double WeightFactor = 1.0, double TasPerIas = 1.0, double GustIasKt = 0,
    double? IdleAtWheelFt = null, double IdleLateS = 0,
    double BankToFlyStraightDeg = 0, double MagneticReadsMoreDeg = 0, bool ExactBank = false);

/// <summary>The scenario matrix (docs/virtual-pilot.md, "Approaches"); the self-test's matrix size counts it.</summary>
static class ApproachScenarios
{
    private static readonly double[] Delays = { 0.5, 1.0 };
    private const double DownwindAlongNm = -1.0;   // abeam the middle of the 2 nm runway
    private static IReadOnlyList<ApproachScenario>? _all;

    public static IReadOnlyList<ApproachScenario> All() => _all ??= Build();

    private static string Inv(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);
    private static string KindName(ApproachAircraftKind k) => k == ApproachAircraftKind.Jet ? "JET" : "LIGHT";
    private static string DelayName(double d) => "d" + Inv(d, "0.0");

    // A height above the field, as the scenario's offset from the path height at the start
    // (ApproachRunways.PathMslFt, which is below the field past the threshold).
    private static double AboveField(double ft, double alongNm)
        => ft - (alongNm * 6076.12 * Math.Tan(3.0 * Math.PI / 180) + new VisualGuidanceProfile().GlideslopeAltitudeBiasFt);

    private static double FinalAlong(ApproachAircraftKind k) => k == ApproachAircraftKind.Jet ? 8.0 : 4.0;
    private static (double Along, double Side) InterceptStart(ApproachAircraftKind k) => k == ApproachAircraftKind.Jet ? (12.0, 3.0) : (6.0, 1.5);

    private static ApproachScenario Final(string name, ApproachRunway r, ApproachAircraftKind k, double cross, double height,
        double delay, int fps = 30, double windFromRel = 0, double windKt = 0, double? tas = null, bool noise = false)
        => new(name, r, k, FinalAlong(k), cross, 0, height, windFromRel, windKt, fps, delay, null, tas, noise);

    // Right of final (side +) heads course − angle to cut toward the line; left heads course + angle.
    private static ApproachScenario Intercept(string name, ApproachRunway r, ApproachAircraftKind k, char side, double angle,
        double delay, double windFromRel = 0, double windKt = 0, double? tas = null)
    {
        var (along, offset) = InterceptStart(k);
        double sign = side == 'R' ? 1 : -1;
        return new(name, r, k, along, sign * offset, -sign * angle, 0, windFromRel, windKt, 30, delay, null, tas);
    }

    private static IReadOnlyList<ApproachScenario> Build()
    {
        var list = new List<ApproachScenario>();
        var kinds = new[] { ApproachAircraftKind.Jet, ApproachAircraftKind.Light };
        var crosses = new (string Name, double Nm)[] { ("x0", 0), ("x0.2R", 0.2), ("x0.2L", -0.2) };
        var heights = new (string Name, double Ft)[] { ("h0", 0), ("h+200", 200), ("h-200", -200) };

        // Final: on the course, offset sideways and vertically.
        foreach (var r in ApproachRunways.All)
            foreach (var k in kinds)
                foreach (var x in crosses)
                    foreach (var h in heights)
                        foreach (double d in Delays)
                            list.Add(Final($"FINAL-{r.Id}-{KindName(k)}-{x.Name}-{h.Name}-{DelayName(d)}", r, k, x.Nm, h.Ft, d));

        // Intercept: on the path's height, cutting toward the line at 30, 45 and 90°.
        foreach (var r in ApproachRunways.All)
            foreach (var k in kinds)
                foreach (char side in new[] { 'L', 'R' })
                    foreach (double angle in new[] { 30.0, 45.0, 90.0 })
                        foreach (double d in Delays)
                            list.Add(Intercept($"INT-{r.Id}-{KindName(k)}-{side}{Inv(angle, "0")}-{DelayName(d)}", r, k, side, angle, d));

        // Downwind: abeam mid-runway, flying the reciprocal, above the field. Not abeam the
        // threshold itself: there visual guidance's behind-the-runway test (bearing within 90° of
        // the course) is decided by rounding, so one side started Extending and the other not.
        foreach (var r in ApproachRunways.All)
            foreach (var k in kinds)
                foreach (char side in new[] { 'L', 'R' })
                    foreach (double d in Delays)
                    {
                        bool jet = k == ApproachAircraftKind.Jet;
                        double offset = (jet ? 3.0 : 1.5) * (side == 'R' ? 1 : -1);
                        list.Add(new($"DW-{r.Id}-{KindName(k)}-{side}-{DelayName(d)}", r, k, DownwindAlongNm, offset, 180,
                            AboveField(jet ? 2000 : 1000, DownwindAlongNm), 0, 0, 30, d, null, null));
                    }

        var a = ApproachRunways.A;
        var jetK = ApproachAircraftKind.Jet;

        // Wind: a 15 kt crosswind on final, and a 15 kt tailwind on a 90° base.
        list.Add(Final("WIND-XW-A-JET-d0.5", a, jetK, 0, 0, 0.5, windFromRel: 90, windKt: 15));
        list.Add(Intercept("WIND-TW-A-JET-d0.5", a, jetK, 'R', 90, 0.5, windFromRel: 90, windKt: 15));

        // Frame rate: the same final at 20, 30 and 60 frames a second.
        foreach (int fps in new[] { 20, 30, 60 })
            list.Add(Final($"FPS-A-JET-f{fps}", a, jetK, 0, 0, 0.5, fps));

        // Step: settled on the path at 6 nm, the pilot holds 1° below their pitch from 40 s.
        foreach (var k in kinds)
            list.Add(new($"STEP-A-{KindName(k)}", a, k, 6.0, 0, 0, 0, 0, 0, 30, 0.5, 40.0, null));

        // Speed: a fast jet and a fast light aircraft, on a 45° intercept and offset on final.
        foreach (var (k, tas, label) in new[] { (jetK, 160.0, "JET160"), (ApproachAircraftKind.Light, 90.0, "LIGHT90") })
        {
            list.Add(Intercept($"SPEED-A-{label}-R45-d0.5", a, k, 'R', 45, 0.5, tas: tas));
            list.Add(Final($"SPEED-A-{label}-x0.2R-h+200-d0.5", a, k, 0.2, 200, 0.5, tas: tas));
        }

        // Noise: the offset final with assumed sensor noise on what visual guidance reads, at 30
        // and 60 frames a second (ApproachSensorNoise).
        foreach (var k in kinds)
            foreach (int fps in new[] { 30, 60 })
                list.Add(Final($"NOISE-A-{KindName(k)}-f{fps}", a, k, 0.2, 200, 0.5, fps, noise: true));

        // Gust: on the centreline and the path, knocked 2° and 4° left, right, left on final, with
        // the tone-following pilot and with one who steers the bank by the callouts alone.
        foreach (var k in kinds)
            foreach (double g in new[] { 2.0, 4.0 })
                foreach (bool bySpeech in new[] { false, true })
                    list.Add(Final($"GUST-A-{KindName(k)}-g{Inv(g, "0")}-{(bySpeech ? "speech" : "tone")}", a, k, 0, 0, 0.5)
                        with { GustBankDeg = g, BankBySpeech = bySpeech });

        AddJoiningFamilies(list, kinds);
        AddVerticalFamilies(list);
        AddDatumFamily(list, kinds);
        AddTouchdownFamilies(list);
        AddDa40Family(list);
        AddCentrelineFamily(list);
        return list;
    }

    /// <summary>
    /// The COWS DA40's landings (2026-12-30, <see cref="Da40Model"/>), each variant with its own profile, from 1 nm out on
    /// the path: three weights at 5 kt slow, on speed and 10 kt fast, with a quick and a slow pilot; a headwind, a tailwind
    /// and a crosswind; the ear pilot; the power off at 50 ft, 3 s late and never; KABQ's thin air; gusts on the airspeed; a steep and a flat
    /// arrival; and a pull to 5° at the flare's start, a balloon.
    /// </summary>
    private static void AddDa40Family(List<ApproachScenario> list)
    {
        var a = ApproachRunways.A;
        foreach (var (kind, name, variant, weights) in new[]
                 {
                     (ApproachAircraftKind.Da40Xls, "XLS", MSFSBlindAssist.Aircraft.DA40.DA40Variant.XLS, new[] { ("light", 0.87), ("mid", 1.0), ("max", 1.126) }),
                     (ApproachAircraftKind.Da40Ng, "NG", MSFSBlindAssist.Aircraft.DA40.DA40Variant.NG, new[] { ("light", 0.87), ("mid", 1.0), ("max", 1.07) }),
                 })
        {
            var profile = new MSFSBlindAssist.Aircraft.DA40.CowsDA40Definition(variant).GetVisualGuidanceProfile();
            double vref = Da40Model.For(kind)!.VrefKt;
            ApproachScenario Da40(string tail, double speed, double delay) => new($"DA40-{name}-{tail}", a, kind, 1.0, 0, 0, 0, 0, 0, 30, delay,
                null, vref + speed, ProfileOverride: profile);
            var speeds = new[] { ("slow", -5.0), ("ref", 0.0), ("fast", 10.0) };
            foreach (var (w, factor) in weights)
                foreach (var (s, dv) in speeds)
                    foreach (double d in Delays)
                        list.Add(Da40($"{w}-{s}-{DelayName(d)}", dv, d) with { WeightFactor = factor });
            foreach (var (s, dv) in speeds)
            {
                list.Add(Da40($"head15-{s}", dv, 0.5) with { WindKt = 15 });
                list.Add(Da40($"tail5-{s}", dv, 0.5) with { WindFromRelDeg = 180, WindKt = 5 });
                list.Add(Da40($"cross10-{s}", dv, 0.5) with { WindFromRelDeg = 90, WindKt = 10 });
                foreach (double d in Delays) list.Add(Da40($"ear-{s}-{DelayName(d)}", dv, d) with { EarPilot = true });
            }
            foreach (double d in Delays)
            {
                list.Add(Da40($"idle50-{DelayName(d)}", 0, d) with { IdleAtWheelFt = 50 });
                list.Add(Da40($"late3-{DelayName(d)}", 0, d) with { IdleLateS = 3 });
                list.Add(Da40($"power-{DelayName(d)}", 0, d) with { IdleLateS = double.PositiveInfinity });
                list.Add(Da40($"kabq-{DelayName(d)}", 0, d) with { TasKt = vref * 1.1, TasPerIas = 1.1 });
                list.Add(Da40($"gusty-{DelayName(d)}", 0, d) with { GustIasKt = 3 });
                list.Add(Da40($"steep-{DelayName(d)}", 0, d) with { AlongNm = 0.35, HeightOffsetFt = 60,
                    Descent = new ApproachVerticalScript(-650, -10000), DescentEndsAtFlare = true });
                list.Add(Da40($"flat-{DelayName(d)}", 0, d) with { AlongNm = 0.35, HeightOffsetFt = -40,
                    Descent = new ApproachVerticalScript(-250, -10000), DescentEndsAtFlare = true });
                list.Add(Da40($"pull5-{DelayName(d)}", 0, d) with { FlarePullDeg = 5.0, FlarePullS = 2.0 });
            }
        }
    }

    /// <summary>
    /// The C680's flight of 2026-12-09 at ENGM 01L (added with VG-32 and the new VG-11, so not in the baselines):
    /// Ctrl+V on final 0.31 nm out, 11 ft above the path, at 102.7 kt with the C680's own profile, the runway's
    /// ground where the navdata puts it (g0) and 14.4 ft under it, as MSFS 2020 has it (g14). And a bounce on
    /// runway A: the jet's wheels on the runway 1.7 s (the C680's 1.66) or 2.5 s, then airborne again; guidance
    /// must stay on through it and switch off only once the second touchdown has stayed down.
    /// </summary>
    // How long the KMIA runs hold the 7° pull (VP_KMIA_PULL_S sweeps it): the model climbs faster at 7° than the
    // aircraft did, so the length is the one that gives the flight's balloon, about 40 ft.
    private static readonly double KmiaPullS =
        double.TryParse(Environment.GetEnvironmentVariable("VP_KMIA_PULL_S"), NumberStyles.Float, CultureInfo.InvariantCulture, out double p) ? p : 4.5;

    /// <summary>
    /// The Skyward Citation Sovereign+'s visual guidance profile, a harness-local copy: this build has no C680 aircraft
    /// definition. The numbers are those of SkywardC680Definition.GetVisualGuidanceProfile on the fork's feature/c680
    /// (8b2e9b919), so the C680 runs fly as they do there.
    /// </summary>
    internal static readonly VisualGuidanceProfile C680Profile = new()
    {
        MaxPitchRateDegPerSec = 2.5, MaxBankRateDegPerSec = 4.0,
        GlideslopeAltitudeBiasFt = 50.0, FlareAltitudeBiasFt = 4.0, FlareTriggerWheelHeightFt = 30.0,
        TonePitchRangeDeg = 10.0, FlareAboveLevelDeg = 0.5,
        // The fit of its eight recorded approaches (docs/virtual-pilot.md, "The C680 flare"): pitch − flight path = −3.35° + 64,562 / V².
        ZeroLiftAttitudeDeg = -3.35,
    };

    /// <summary>
    /// CENTRE (2026-12-30): finals flown exactly on the cue by an aircraft that needs a little bank to fly straight, where the
    /// sim's magnetic variation is not the navdata's, or both, in calm air and in a crosswind from either side. The DA40 NG
    /// followed the cue so at KABQ 08 and landed 33 to 42 ft right of the centreline: <c>exact</c> is that pilot, 1.2 s late with no
    /// dead band; the others are the usual pilot, who cannot tell half a degree of bank. Settled on final, or joining it late
    /// (<c>late</c>: 200 ft beside it 1.5 nm out, closing at 3°, as its second and third landings were).
    /// </summary>
    private static void AddCentrelineFamily(List<ApproachScenario> list)
    {
        var a = ApproachRunways.A;
        var kinds = new[] { ApproachAircraftKind.Jet, ApproachAircraftKind.Light, ApproachAircraftKind.C680 };
        foreach (var k in kinds)
        {
            string kind = k == ApproachAircraftKind.C680 ? "C680" : KindName(k);
            var profile = k == ApproachAircraftKind.C680 ? C680Profile : null;
            foreach (var (label, bank, mag) in new[] { ("calm", 0.0, 0.0), ("bankL", -0.4, 0.0), ("magL", 0.0, -0.25), ("bothL", -0.4, -0.25), ("bothR", 0.4, 0.4) })
                foreach (double wind in new[] { 0.0, 15.0, -15.0 })
                foreach (bool exact in new[] { true, false })
                {
                    string w = wind == 0 ? "w0" : wind > 0 ? "wR15" : "wL15";
                    list.Add(new($"CENTRE-A-{kind}-{label}-{w}{(exact ? "-exact" : "")}", a, k, k == ApproachAircraftKind.Light ? 4.0 : 8.0, 0, 0, 0, wind < 0 ? -90 : 90,
                        Math.Abs(wind), 30, exact ? 1.2 : 0.5, null, null, ProfileOverride: profile, BankToFlyStraightDeg: bank, MagneticReadsMoreDeg: mag, ExactBank: exact));
                }
            foreach (int side in new[] { 1, -1 })
            foreach (bool exact in new[] { true, false })
                list.Add(new($"CENTRE-A-{kind}-bothL-late{(side > 0 ? 'R' : 'L')}{(exact ? "-exact" : "")}", a, k, 1.5, side * 200.0 / 6076.12, -3.0 * side, 0, 0, 0,
                    30, exact ? 1.2 : 0.5, null, null, ProfileOverride: profile, BankToFlyStraightDeg: -0.4, MagneticReadsMoreDeg: -0.25, ExactBank: exact));
        }
    }

    private static void AddTouchdownFamilies(List<ApproachScenario> list)
    {
        var a = ApproachRunways.A;
        var c680 = C680Profile;
        var c680K = ApproachAircraftKind.C680;
        // Flown as the C680 model since 2026-12-13 (slowing at idle in the flare); the jet before.
        foreach (double g in new[] { 0.0, 14.4 })
            foreach (double d in Delays)
                list.Add(new($"ENGM-C680-g{Inv(g, "0")}-{DelayName(d)}", a, c680K, 0.312, 0, 0, 10.9, 0, 0, 30, d, null, 102.7,
                    GroundBelowFt: g, ProfileOverride: c680));
        // The C680's landing of 2026-12-13 at KJFK 13L: Ctrl+V 0.014 nm past the threshold, 11 ft above the path, 57 ft
        // of datum, 106 kt; once following the cue, once pulling to 7° at the flare's start for 2.5 s as the pilot did
        // (a balloon to 42 ft, +305 fpm). And the ENGM start with the same pull.
        foreach (double d in Delays)
        {
            list.Add(new($"KJFK-C680-{DelayName(d)}", a, c680K, -0.0139, 0.0018, 0, 11.2, 0, 0, 30, d, null, 106.0, ProfileOverride: c680));
            list.Add(new($"KJFK-C680-pull7-{DelayName(d)}", a, c680K, -0.0139, 0.0018, 0, 11.2, 0, 0, 30, d, null, 106.0,
                ProfileOverride: c680, FlarePullDeg: 7.0, FlarePullS: 2.5));
        }
        list.Add(new("ENGM-C680-pull7-d0.5", a, c680K, 0.312, 0, 0, 10.9, 0, 0, 30, 0.5, null, 102.7,
            ProfileOverride: c680, FlarePullDeg: 7.0, FlarePullS: 2.5));
        // The C680's landing of 2026-12-14 at KMIA 09 (one tone): a fast final, 1,000 fpm down to the flare against about
        // 630 wanted, 120 kt into 8 kt of headwind (112 kt over the ground), started 0.38 nm out 80 ft above the path.
        // `fast`: the pilot then follows the cue. `fast-pull7`: the pilot pulls to 7° and holds it 10 s from the flare's
        // start, as flown (a balloon from 42 to 81 ft), then follows. `-ear`: the pilot hears only what the one tone
        // conveys. And the ear pilot on the earlier C680 landings and on a C680, a jet and a light final.
        var fast = new ApproachVerticalScript(-1000, -10000);
        foreach (bool ear in new[] { false, true })
            foreach (double d in Delays)
            {
                string tail = (ear ? "-ear" : "") + "-" + DelayName(d);
                list.Add(new($"KMIA-C680-fast{tail}", a, c680K, 0.38, 0, 0, 80, 0, 8, 30, d, null, 120.0,
                    ProfileOverride: c680, Descent: fast, DescentEndsAtFlare: true, EarPilot: ear));
                list.Add(new($"KMIA-C680-fast-pull7{tail}", a, c680K, 0.38, 0, 0, 80, 0, 8, 30, d, null, 120.0,
                    ProfileOverride: c680, Descent: fast, DescentEndsAtFlare: true, EarPilot: ear, FlarePullDeg: 7.0, FlarePullS: KmiaPullS));
            }
        foreach (double d in Delays)
        {
            list.Add(new($"KJFK-C680-ear-{DelayName(d)}", a, c680K, -0.0139, 0.0018, 0, 11.2, 0, 0, 30, d, null, 106.0, ProfileOverride: c680, EarPilot: true));
            list.Add(new($"ENGM-C680-ear-{DelayName(d)}", a, c680K, 0.312, 0, 0, 10.9, 0, 0, 30, d, null, 102.7, ProfileOverride: c680, EarPilot: true));
            list.Add(new($"EAR-A-C680-{DelayName(d)}", a, c680K, 2.0, 0, 0, 0, 0, 0, 30, d, null, 106.0, ProfileOverride: c680, EarPilot: true));
            list.Add(Final($"EAR-A-JET-{DelayName(d)}", a, ApproachAircraftKind.Jet, 0, 0, d) with { AlongNm = 3.0, EarPilot = true });
            list.Add(Final($"EAR-A-LIGHT-{DelayName(d)}", a, ApproachAircraftKind.Light, 0, 0, d) with { AlongNm = 2.0, EarPilot = true });
        }
        foreach (double s in new[] { 1.7, 2.5 })
            list.Add(Final($"BOUNCE-A-JET-s{Inv(s, "0.0")}", a, ApproachAircraftKind.Jet, 0, 0, 0.5) with { BounceGroundS = s });
    }

    // Where the path starts and how steep it is (2026-11-06): runway C's displaced threshold (3,471 ft,
    // KJFK 22R's) and runway D's PAPI at 4° with no ILS. On final on the path and 200 ft off it, and on a
    // 30° intercept, both aircraft, the 0.5 s pilot. Measured against the landing threshold and the
    // runway's own angle, so visual guidance aiming at the runway end, or flying 3°, shows as path error.
    private static void AddDatumFamily(List<ApproachScenario> list, ApproachAircraftKind[] kinds)
    {
        const double d = 0.5;
        var heights = new (string Name, double Ft)[] { ("h0", 0), ("h+200", 200), ("h-200", -200) };
        foreach (var r in ApproachRunways.Datum)
            foreach (var k in kinds)
            {
                foreach (var h in heights)
                    list.Add(Final($"DATUM-{r.Id}-{KindName(k)}-{h.Name}", r, k, 0, h.Ft, d));
                foreach (char side in new[] { 'L', 'R' })
                    list.Add(Intercept($"DATUM-{r.Id}-{KindName(k)}-INT-{side}30", r, k, side, 30, d));
            }
    }

    // The vertical path (visual guidance stage 5): finals that start high or low, joins after ATC's
    // "descend and maintain", and a vectoring start well above the path. Runway A, the 0.5 s pilot.
    private static void AddVerticalFamilies(List<ApproachScenario> list)
    {
        var a = ApproachRunways.A;
        const double d = 0.5;
        static double Sign(char side) => side == 'R' ? 1 : -1;
        var jet = ApproachAircraftKind.Jet;
        var light = ApproachAircraftKind.Light;

        // On the centreline and the course, at that distance and that far off the path, already
        // descending at the path's angle. "Too high" is due on a4 (jet) and a2 (light), "Too low" on
        // a3-h-400 (jet) and a1.5 (light), neither on the others.
        foreach (var (k, along, height) in new[]
                 {
                     (jet, 8.0, 600.0), (jet, 4.0, 600.0), (jet, 3.0, -400.0), (jet, 6.0, -250.0),
                     (light, 4.0, 300.0), (light, 2.0, 400.0), (light, 1.5, -150.0), (light, 3.0, -100.0),
                 })
            list.Add(new($"VERT-A-{KindName(k)}-a{Inv(along, "0.##")}-h{Inv(height, "+0;-0")}", a, k, along, 0, 0, height,
                0, 0, 30, d, null, null));

        // ATC's "descend and maintain" on the 30° intercept: the jet 1,000 ft above the path, the light
        // aircraft 500, descending to a level near the path at the join (DESC) or well above it (DESCHIGH).
        foreach (var k in new[] { jet, light })
            foreach (char side in new[] { 'L', 'R' })
            {
                bool isJet = k == jet;
                var (along, offset) = InterceptStart(k);
                double s = Sign(side);
                double above = isJet ? 1000 : 500, vs = isJet ? -1500 : -700;
                foreach (var (family, levelAt) in new[] { ("DESC", isJet ? 2500.0 : 1300.0), ("DESCHIGH", isJet ? 3500.0 : 1900.0) })
                    list.Add(new ApproachScenario($"{family}-A-{KindName(k)}-{side}", a, k, along, s * offset, -s * 30, above,
                        0, 0, 30, d, null, null) with { Descent = new ApproachVerticalScript(vs, levelAt) });
            }

        // The vectoring start flying parallel inbound, level, the jet 1,000 ft and the light aircraft 400 ft above the path.
        foreach (var k in new[] { jet, light })
            foreach (char side in new[] { 'L', 'R' })
            {
                bool isJet = k == jet;
                list.Add(new ApproachScenario($"VECHIGH-A-{KindName(k)}-{side}-par", a, k, isJet ? 10.0 : 5.0,
                    Sign(side) * (isJet ? 2.0 : 1.0), 0, isJet ? 1000 : 400, 0, 0, 30, d, null, null) with { StartLevel = true });
            }

        // The vectoring start far abeam ("cleared visual" from well beside final), flying parallel inbound,
        // level at the path's height for its distance along: the jet 9 nm out and 4 nm abeam, the light
        // aircraft 4.5 nm out and 2 nm abeam. Here the path at the along-course distance is far under the
        // planned descent (the stage-5 final review's finding 1); the VEC starts, 2 nm and 1 nm abeam, never
        // reach that geometry.
        foreach (var k in new[] { jet, light })
            foreach (char side in new[] { 'L', 'R' })
            {
                bool isJet = k == jet;
                list.Add(new ApproachScenario($"VECWIDE-A-{KindName(k)}-{side}-par", a, k, isJet ? 9.0 : 4.5,
                    Sign(side) * (isJet ? 4.0 : 2.0), 0, 0, 0, 0, 30, d, null, null) with { StartLevel = true });
            }
    }

    // Joining final (visual guidance stage 4): positions BA must vector from, the far side of the
    // field, a cut that crosses final too close in, a press in a turn, an ATC heading that stops
    // crossing final, and a shallow ATC cut. Each side: + right of the centreline facing the runway.
    private static void AddJoiningFamilies(List<ApproachScenario> list, ApproachAircraftKind[] kinds)
    {
        var a = ApproachRunways.A;
        const double d = 0.5;
        static double Sign(char side) => side == 'R' ? 1 : -1;
        ApproachScenario At(string name, ApproachRunway r, ApproachAircraftKind k, double along, double cross, double rel, double height)
            => new(name, r, k, along, cross, rel, height, 0, 0, 30, d, null, null);

        // Vectoring: level at the path's height beside a long final, flying parallel inbound or outbound.
        foreach (var r in ApproachRunways.All)
            foreach (var k in kinds)
                foreach (char side in new[] { 'L', 'R' })
                    foreach (var (dir, rel) in new[] { ("par", 0.0), ("away", 180.0) })
                    {
                        bool jet = k == ApproachAircraftKind.Jet;
                        list.Add(At($"VEC-{r.Id}-{KindName(k)}-{side}-{dir}-{DelayName(d)}", r, k, jet ? 10.0 : 5.0,
                            Sign(side) * (jet ? 2.0 : 1.0), rel, 0) with { StartLevel = true });
                    }

        // Far side: past the runway's far end, beside it, flying back toward the field, above it.
        foreach (var r in ApproachRunways.All)
            foreach (var k in kinds)
                foreach (char side in new[] { 'L', 'R' })
                {
                    bool jet = k == ApproachAircraftKind.Jet;
                    double along = jet ? -4.0 : -3.0;
                    list.Add(At($"FAR-{r.Id}-{KindName(k)}-{side}-{DelayName(d)}", r, k, along, Sign(side) * (jet ? 1.0 : 0.5), 180,
                        AboveField(jet ? 2000 : 1000, along)));
                }

        // Far side at speed (the first sim flight, 2026-11-06, Fenix A320 off KATL 27R): climbed out past
        // the far end and level about 4,000 ft above the field, flying away from it, at an airliner's clean
        // speeds. Every other pattern start flies 140 kt; the capture law's turn rate outruns a 25° bank
        // above about 180 kt.
        foreach (char side in new[] { 'L', 'R' })
            foreach (double tas in new[] { 210.0, 250.0 })
                foreach (double dly in Delays)
                    list.Add(new ApproachScenario($"FARFAST-A-JET-{side}-t{Inv(tas, "0")}-{DelayName(dly)}", a, ApproachAircraftKind.Jet,
                        -12.5, Sign(side) * 0.5, 0, AboveField(4000, -12.5), 0, 0, 30, dly, null, tas) with { StartLevel = true });

        // Slowing down (the owner's A320 visual approaches, 2026-11-06): pressed at 230 or 210 kt, 190 for the
        // turns, 180 on final, 140 from 6 to 4 nm (ApproachSlowing). The far side as the first sim flight; a
        // "cleared visual" 12 nm out and 4 nm beside final, flying parallel; ATC's 30° intercept; a downwind
        // abeam the runway 3 nm out, 2,000 ft above the field. The owner: approaches usually start 18 to 14 nm
        // out, so the "cleared visual" and the intercept also start there. On ATC's intercept the pilot descends
        // as cleared ("descend and maintain"), since joining leaves the altitude to ATC.
        var slowStarts = new (string Name, double Along, double Cross, double Rel, double Height, double Tas, bool Level,
            ApproachVerticalScript? Descent)[]
        {
            ("FAR", -12.5, 0.5, 0, AboveField(4000, -12.5), 230, true, null),
            ("VEC", 12.0, 4.0, 0, 0, 230, true, null),
            ("VEC14", 14.0, 4.0, 0, 0, 230, true, null),
            ("VEC18", 18.0, 4.0, 0, 0, 230, true, null),
            ("INT", 12.0, 3.0, -30, 0, 210, false, new ApproachVerticalScript(-1500, 2500)),
            ("INT14", 14.0, 3.0, -30, 0, 230, false, new ApproachVerticalScript(-1500, 3000)),
            ("INT18", 18.0, 4.0, -30, 0, 230, false, new ApproachVerticalScript(-1500, 3500)),
            ("DW", DownwindAlongNm, 3.0, 180, AboveField(2000, DownwindAlongNm), 210, false, null),
        };
        foreach (var st in slowStarts)
            foreach (char side in new[] { 'L', 'R' })
                foreach (double dly in Delays)
                    list.Add(new ApproachScenario($"SLOW-{st.Name}-A-JET-{side}-t{Inv(st.Tas, "0")}-{DelayName(dly)}", a,
                        ApproachAircraftKind.Jet, st.Along, Sign(side) * st.Cross, Sign(side) * st.Rel, st.Height, 0, 0, 30, dly,
                        null, st.Tas) with { StartLevel = st.Level, Slowing = new ApproachSlowing(), Descent = st.Descent });

        foreach (var k in kinds)
            foreach (char side in new[] { 'L', 'R' })
            {
                bool jet = k == ApproachAircraftKind.Jet;
                double s = Sign(side);
                var (intAlong, intSide) = InterceptStart(k);

                // Too close: cutting toward the line at 45°, crossing it inside the minimum final (jet 5.5 nm, light 0.8).
                list.Add(At($"CLOSE-A-{KindName(k)}-{side}-{DelayName(d)}", a, k, jet ? 7.5 : 1.8, s * (jet ? 2.0 : 1.0), -s * 45, 0));

                // Turning: the intercept start, parallel and banked 20° toward the line, turning to a 30° cut.
                list.Add(At($"TURN-A-{KindName(k)}-{side}-{DelayName(d)}", a, k, intAlong, s * intSide, 0, 0)
                    with { StartLevel = true, StartBankDeg = -s * 20, Turns = new[] { (0.0, -s * 30) } });

                // Heading change: on the 30° intercept, the pilot turns parallel at 20 s and to a 45° cut at 60 s.
                list.Add(At($"NOCROSS-A-{KindName(k)}-{side}-{DelayName(d)}", a, k, intAlong, s * intSide, -s * 30, 0)
                    with { Turns = new[] { (20.0, 0.0), (60.0, -s * 45) } });

                // Beside final (the C680's first flight, 2026-12-07): a 20° cut that crosses final outside the
                // minimum final (jet 8 nm out and 0.6 nm to the side, light 4 nm and 0.3 nm), then the pilot
                // lines up parallel just before the turn cue would come, about 0.21 nm (jet) and 0.14 nm
                // (light) beside final, and follows the tones from there.
                list.Add(At($"BESIDE-A-{KindName(k)}-{side}-{DelayName(d)}", a, k, jet ? 8.0 : 4.0, s * (jet ? 0.6 : 0.3), -s * 20, 0)
                    with { Turns = new[] { (jet ? 26.0 : 24.0, 0.0) } });
            }

        // Shallow: a 15° cut from far out, crossing final at about 8.8 nm (jet) and 4.4 nm (light).
        foreach (var r in ApproachRunways.All)
            foreach (var k in kinds)
                foreach (char side in new[] { 'L', 'R' })
                {
                    bool jet = k == ApproachAircraftKind.Jet;
                    list.Add(At($"SHALLOW-{r.Id}-{KindName(k)}-{side}-{DelayName(d)}", r, k, jet ? 20.0 : 10.0,
                        Sign(side) * (jet ? 3.0 : 1.5), -Sign(side) * 15, 0));
                }
    }
}
