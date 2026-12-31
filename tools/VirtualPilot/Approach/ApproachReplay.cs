using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Services.Volanta;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Utils;

namespace VirtualPilot.Approach;

/// <summary>
/// `approach --replay RECORDING`: feeds the frames of a flight recording (VP-2) open loop to a fresh
/// <see cref="VisualGuidanceManager"/>, on a runway built from the recording's <c>start</c> line, with the
/// recorded times as its clock. The aircraft flies as it did in the sim, so the replay shows what this
/// build would have said and asked for on that flight, side by side with what the flight's build did,
/// up to where the pilot would have flown differently. Prints the phase changes, the spoken lines of
/// both, and a trace every <c>TraceEveryS</c>.
/// </summary>
static class ApproachReplay
{
    private const double TraceEveryS = 2.0;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly DateTime ClockStart = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    // By reflection, so the replay still builds against an app from before the touchdown came from SIM ON GROUND.
    private static readonly System.Reflection.MethodInfo? OnGroundHook = typeof(VisualGuidanceManager).GetMethod("UpdateOnGround");

    private sealed record Approach(Dictionary<string, string> Start, List<Dictionary<string, string>> Frames,
        List<(double T, string Text)> Said, string StartStamp)
    {
        /// <summary>The indicated airspeed, about once a second (the state lines).</summary>
        public List<(double T, double IasKt)> Airspeeds { get; } = new();

        /// <summary>The airspeed at <paramref name="t"/>, between the two readings round it; NaN with none.</summary>
        public double IasAt(double t)
        {
            if (Airspeeds.Count == 0) return double.NaN;
            int i = Airspeeds.FindIndex(a => a.T >= t);
            if (i < 0) return Airspeeds[^1].IasKt;
            if (i == 0) return Airspeeds[0].IasKt;
            var (t0, v0) = Airspeeds[i - 1];
            var (t1, v1) = Airspeeds[i];
            return t1 > t0 ? v0 + (v1 - v0) * (t - t0) / (t1 - t0) : v1;
        }

        /// <summary>
        /// The aircraft's own vertical speed at frame <paramref name="i"/>, fpm: the altitude's change over the last 0.3 s.
        /// A recording's vs is what guidance read, which before 2026-12-30 was the DA40's slow indicator (VG-38).
        /// </summary>
        public double VerticalVelocityFpm(int i)
        {
            int j = i;
            while (j > 0 && D(Frames[i], "t") - D(Frames[j], "t") < 0.3) j--;
            double dt = D(Frames[i], "t") - D(Frames[j], "t");
            return dt > 0.1 ? (D(Frames[i], "alt") - D(Frames[j], "alt")) / dt * 60.0 : double.NaN;
        }
    }

    public static int Run(Options opt)
    {
        var approaches = Read(opt.Replay!);
        if (approaches.Count == 0) { Console.WriteLine($"no VGREC start line in {opt.Replay}"); return 2; }
        for (int i = 0; i < approaches.Count; i++)
            Console.WriteLine($"approach {i + 1}: {approaches[i].StartStamp} {approaches[i].Start.GetValueOrDefault("apt")} " +
                              $"rwy {approaches[i].Start.GetValueOrDefault("rwy")}, {approaches[i].Frames.Count} frames");
        int pick = opt.ReplayApproach > 0 ? opt.ReplayApproach : approaches.Count;
        if (pick > approaches.Count) { Console.WriteLine($"--approach {pick}: the file has {approaches.Count}"); return 2; }
        var ap = approaches[pick - 1];
        Console.WriteLine($"replaying approach {pick}");

        var profile = ProfileFor(opt.Aircraft, ap.Start);
        if (profile == null) return 2;
        Console.WriteLine($"profile: flareBias {profile.FlareAltitudeBiasFt.ToString(Inv)}, gsBias {profile.GlideslopeAltitudeBiasFt.ToString(Inv)}, " +
                          $"flare height {profile.FlareTriggerWheelHeightFt.ToString(Inv)}, minimum final {profile.MinimumFinalNm.ToString(Inv)}");
        var (runway, airport) = RunwayFrom(ap.Start);

        using var recording = opt.Record != null ? new StreamWriter(opt.Record) : null;
        double t = 0;
        var savedClock = SimClock.Override;
        SimClock.Override = () => ClockStart.AddSeconds(t);
        try
        {
            var speech = new ApproachSpeech(() => t);
            var vg = new VisualGuidanceManager(speech) { HeadlessForHarness = true };
            ApproachRunner.FlightRecordHook?.SetValue(vg, recording != null ? (Action<string>)recording.WriteLine : _ => { });
            vg.Toggle();
            vg.Initialize(runway, airport, HandFlyWaveType.Triangle, 0.0, HandFlyWaveType.Sine, 0.0, false, profile);

            string lastLoggedPhase = "", lastPhase = "";
            double nextTrace = 0;
            int spoken = 0;
            Console.WriteLine("    t   logged phase / replay phase      dBank log/new     dPitch log/new   pitch  bank   xte     dist  agl(datum)");
            for (int i = 0; i < ap.Frames.Count; i++)
            {
                var f = ap.Frames[i];
                t = D(f, "t");
                VgFeed.VerticalVelocityHook?.Invoke(vg, new object[] { ap.VerticalVelocityFpm(i) });
                VgFeed.AirspeedHook?.Invoke(vg, new object[] { ap.IasAt(t) });
                vg.UpdateLatitude(D(f, "lat"));
                vg.UpdateLongitude(D(f, "lon"));
                vg.UpdateAltitudeMSL(D(f, "alt"));
                vg.UpdateHeading(D(f, "hdg"));
                vg.UpdateGroundSpeed(D(f, "gs"));
                vg.UpdateVerticalSpeed(D(f, "vs"));
                vg.UpdateGroundTrack(D(f, "trk"));
                // Recorded since 2026-12-30 (VG-40); an older recording flies the magnetic track, as its flight did.
                if (f.ContainsKey("trkT")) vg.UpdateGroundTrackTrue(D(f, "trkT"));
                vg.UpdatePitch(D(f, "pitch"));
                // The record's bank is right positive (StandardBank); the manager caches SimConnect's left-positive one.
                vg.UpdateBank(-D(f, "bank"));
                if (f.ContainsKey("aoa")) vg.UpdateAoA(D(f, "aoa"));
                // The recording has no SIM ON GROUND: on the ground when the recorded height above the ground
                // under the aircraft is within the profile's datum-to-wheels distance.
                OnGroundHook?.Invoke(vg, new object[] { D(f, "agl") - profile.FlareAltitudeBiasFt <= 0 });
                vg.UpdateAGL(D(f, "agl"));
                vg.ProcessUpdate();
                if (!vg.IsActive) { Console.WriteLine($"{N(t, "0.000")} visual guidance switched itself off"); break; }

                string loggedPhase = f["ph"], phase = vg.PhaseForHarness;
                bool changed = loggedPhase != lastLoggedPhase || phase != lastPhase;
                if (changed || t >= nextTrace)
                {
                    if (t >= nextTrace) nextTrace = Math.Floor(t / TraceEveryS) * TraceEveryS + TraceEveryS;
                    double datum = D(f, "alt") - D(ap.Start, "elev");
                    Console.WriteLine($"{N(t, "0.000"),8} {loggedPhase,-12}/ {phase,-16} {N(D(f, "dBank"), "0.0"),6}/{N(vg.DesiredBankForHarness, "0.0"),6}  " +
                                      $"{N(D(f, "dPitch"), "0.00"),6}/{N(vg.DesiredPitchForHarness, "0.00"),6}  {N(D(f, "pitch"), "0.00"),6} {N(D(f, "bank"), "0.0"),5} " +
                                      $"{N(D(f, "xte"), "0.000"),7} {N(D(f, "dist"), "0.00"),6} {N(datum, "0.0"),6}{(changed ? "  <- phase" : "")}");
                    lastLoggedPhase = loggedPhase; lastPhase = phase;
                }
                for (; spoken < speech.Lines.Count; spoken++)
                    Console.WriteLine($"{N(speech.Lines[spoken].T, "0.000"),8}   replay says{(speech.Lines[spoken].Immediate ? " !" : "  ")} {speech.Lines[spoken].Text}");
            }
            Console.WriteLine("logged lines:");
            foreach (var (st, text) in ap.Said) Console.WriteLine($"{N(st, "0.000"),8}   flight said   {text}");
            return 0;
        }
        finally
        {
            SimClock.Override = savedClock;
        }
    }

    /// <summary>The named aircraft definition's own profile (its type name, as in the app), else the A320 default with the recording's two biases.</summary>
    private static VisualGuidanceProfile? ProfileFor(string? aircraft, Dictionary<string, string> start)
    {
        if (aircraft == null)
            return new VisualGuidanceProfile { GlideslopeAltitudeBiasFt = D(start, "gsBias"), FlareAltitudeBiasFt = D(start, "flareBias") };
        var type = typeof(IAircraftDefinition).Assembly.GetTypes()
            .FirstOrDefault(t => typeof(IAircraftDefinition).IsAssignableFrom(t) && !t.IsAbstract
                                 && (t.Name == aircraft || t.FullName == aircraft));
        if (type == null) { Console.WriteLine($"--aircraft {aircraft}: no aircraft definition of that name"); return null; }
        // The two DA40s are one definition: the recording says which airframe flew it.
        if (type == typeof(MSFSBlindAssist.Aircraft.DA40.CowsDA40Definition))
            return new MSFSBlindAssist.Aircraft.DA40.CowsDA40Definition(
                start.GetValueOrDefault("ac")?.EndsWith("XLS", StringComparison.Ordinal) == true
                    ? MSFSBlindAssist.Aircraft.DA40.DA40Variant.XLS : MSFSBlindAssist.Aircraft.DA40.DA40Variant.NG).GetVisualGuidanceProfile();
        var def = (IAircraftDefinition)Activator.CreateInstance(type)!;
        return def.GetVisualGuidanceProfile();
    }

    /// <summary>A runway whose landing threshold, courses, elevation and glide path are the recording's.</summary>
    private static (Runway, Airport) RunwayFrom(Dictionary<string, string> s)
    {
        double lat = D(s, "lat"), lon = D(s, "lon"), crs = D(s, "crs"), crsMag = D(s, "crsMag"), elev = D(s, "elev");
        var (endLat, endLon) = VolantaTrafficCalculator.Project(lat, lon, crs, 2.0);
        var runway = new Runway
        {
            AirportICAO = s.GetValueOrDefault("apt") ?? "ZZZZ", RunwayID = s.GetValueOrDefault("rwy") ?? "R",
            Heading = crs, HeadingMag = crsMag, StartLat = lat, StartLon = lon, EndLat = endLat, EndLon = endLon,
            Length = 2.0 * 6076.12, ThresholdOffset = 0, Width = 150, ThresholdElevation = elev,
            GlideslopeAngleDeg = D(s, "gp"), PapiAngleDeg = 0,
        };
        var airport = new Airport
        {
            ICAO = runway.AirportICAO, Name = "Replay", City = "", Country = "", Latitude = lat, Longitude = lon,
            Altitude = elev, MagVar = ApproachRunways.Norm(crs - crsMag + 180) - 180,
        };
        return (runway, airport);
    }

    /// <summary>The recording's approaches, split at each start line (with the log's own prefix or without).</summary>
    private static List<Approach> Read(string path)
    {
        var list = new List<Approach>();
        Approach? cur = null;
        foreach (string line in File.ReadLines(path))
        {
            int at = line.IndexOf("VGREC ", StringComparison.Ordinal);
            if (at < 0) continue;
            string body = line[(at + 6)..];
            string kind = body.Split(' ', 2)[0];
            string rest = body.Length > kind.Length ? body[(kind.Length + 1)..] : "";
            if (kind == "start")
            {
                cur = new Approach(Fields(rest), new(), new(), at > 0 ? line[..Math.Min(23, at)] : "");
                list.Add(cur);
            }
            else if (cur == null) continue;
            else if (kind == "f") cur.Frames.Add(Fields(rest));
            else if (kind == "state") { var s = Fields(rest); cur.Airspeeds.Add((D(s, "t"), D(s, "ias"))); }
            else if (kind == "say")
            {
                int textAt = rest.IndexOf("text=", StringComparison.Ordinal);
                var head = Fields(textAt > 0 ? rest[..textAt] : rest);
                cur.Said.Add((D(head, "t"), textAt >= 0 ? rest[(textAt + 5)..] : ""));
            }
        }
        return list;
    }

    private static Dictionary<string, string> Fields(string s)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string kv in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = kv.IndexOf('=');
            if (eq > 0) d[kv[..eq]] = kv[(eq + 1)..];
        }
        return d;
    }

    private static double D(Dictionary<string, string> d, string key)
        => d.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, Inv, out double x) ? x : double.NaN;

    private static string N(double v, string f) => v.ToString(f, Inv);
}
