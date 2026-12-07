using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Output Alt+P: the PFD readout window, as the Fenix, PMDG 737, 757 and DA40 open on that key. Its rows are the FMA
/// (<see cref="FmaStateRows"/>), the AP / YD / FD line from their button rows, then the crew seat's PFD needles for its
/// active nav source (<see cref="C680PfdReadout"/>). The needles' variables are on-request reads, never batched: the
/// window asks for the ones its source needs each time it reads (VAR-7).
/// </summary>
public partial class SkywardC680Definition
{
    // The nav source each PFD shows its needles for, copied by C680SwitchMirror (an indexed L:var, [C680-3]).
    private const string NavSourceKeyPrefix = "C680_NAV_SOURCE_";

    // One NAV receiver's values, by receiver number (1, 2).
    private static string HasNavKey(int n) => $"C680_NAV_HAS_NAV_{n}";
    private static string HasLocKey(int n) => $"C680_NAV_HAS_LOC_{n}";
    private static string HasGsKey(int n) => $"C680_NAV_HAS_GS_{n}";
    private static string CdiKey(int n) => $"C680_NAV_CDI_{n}";
    private static string GsErrorKey(int n) => $"C680_NAV_GS_ERROR_{n}";

    private const string GpsXtkKey = "C680_GPS_XTK", GpsCdiScaleKey = "C680_GPS_CDI_SCALE", GpsHasGpKey = "C680_GPS_HAS_GP",
        GpsVertErrorKey = "C680_GPS_VERT_ERROR", GpsGsiScaleKey = "C680_GPS_GSI_SCALE", FmsActiveKey = "C680_FMS_ACTIVE";

    private static Dictionary<string, SimVarDefinition> BuildPfdReadoutVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        AddReadout(v, NavSourceKeyPrefix + "1", C680SwitchMirror.NavSource1, "Left PFD Nav Source", "number", "0");
        AddReadout(v, NavSourceKeyPrefix + "2", C680SwitchMirror.NavSource2, "Right PFD Nav Source", "number", "0");
        foreach (int n in new[] { 1, 2 })
        {
            AddFlag(v, HasNavKey(n), $"NAV HAS NAV:{n}", $"NAV {n} Signal", "No", "Yes", simvar: true);
            AddFlag(v, HasLocKey(n), $"NAV HAS LOCALIZER:{n}", $"NAV {n} Localizer", "No", "Yes", simvar: true);
            AddFlag(v, HasGsKey(n), $"NAV HAS GLIDE SLOPE:{n}", $"NAV {n} Glideslope", "No", "Yes", simvar: true);
            AddSimReadout(v, CdiKey(n), $"NAV CDI:{n}", $"NAV {n} Course Deviation", "number", "0");
            AddSimReadout(v, GsErrorKey(n), $"NAV GLIDE SLOPE ERROR:{n}", $"NAV {n} Glideslope Error", "degrees", "0.00");
        }
        AddSimReadout(v, GpsXtkKey, "GPS WP CROSS TRK", "FMS Cross Track", "meters", "0");
        AddSimReadout(v, GpsCdiScaleKey, "GPS CDI SCALING", "FMS CDI Scale", "meters", "0");
        AddFlag(v, GpsHasGpKey, "GPS HAS GLIDEPATH", "FMS Glidepath", "No", "Yes", simvar: true);
        AddSimReadout(v, GpsVertErrorKey, "GPS VERTICAL ERROR", "FMS Glidepath Error", "meters", "0");
        AddSimReadout(v, GpsGsiScaleKey, "GPS GSI SCALING", "FMS Glidepath Scale", "meters", "0");
        return v;
    }

    /// <summary>How long one on-request read may take before its row says "not available".</summary>
    private const int PfdReadTimeoutMs = 1500;

    /// <summary>The readout's rows now: the needles' variables read fresh for the crew seat's PFD and its source.</summary>
    internal async Task<IReadOnlyList<string>> PfdReadoutRowsAsync(SimConnectManager sc)
    {
        Task<double?> Read(string key) => sc.ReadFreshAsync(key, PfdReadTimeoutMs);
        static bool? Flag(double? v) => v == null ? null : v.Value > 0.5;

        int pfd = C680Seat.PfdIndex(CurrentSeat);
        double? source = await Read(NavSourceKeyPrefix + pfd);
        C680NavNeedles needles;
        if (source is { } s && Math.Round(s) is 0 or 1)
        {
            int n = (int)Math.Round(s) + 1;
            var reads = new[] { HasNavKey(n), HasLocKey(n), HasGsKey(n), CdiKey(n), GsErrorKey(n) }.Select(Read).ToArray();
            await Task.WhenAll(reads);
            needles = new C680NavNeedles(source, HasNav: Flag(reads[0].Result), HasLocalizer: Flag(reads[1].Result),
                HasGlideslope: Flag(reads[2].Result), Cdi: reads[3].Result, GlideslopeErrorDeg: reads[4].Result);
        }
        else if (source is { } g && Math.Round(g) is 2 or 3)
        {
            var reads = new[] { FmsActiveKey, GpsXtkKey, GpsCdiScaleKey, GpsHasGpKey, GpsVertErrorKey, GpsGsiScaleKey }.Select(Read).ToArray();
            await Task.WhenAll(reads);
            needles = new C680NavNeedles(source, FmsActive: Flag(reads[0].Result), CrossTrackM: reads[1].Result,
                CdiScaleM: reads[2].Result, HasGlidepath: Flag(reads[3].Result), VerticalErrorM: reads[4].Result,
                GsiScaleM: reads[5].Result);
        }
        else needles = new C680NavNeedles(source);

        // AP, YD and the directors are announced rows, kept current by the batch.
        string autopilot = C680PfdReadout.AutopilotRow(ReadNow(sc, "C680_AP_MASTER"), ReadNow(sc, "C680_AP_YD"),
            ReadNow(sc, "C680_AP_FD_L"), ReadNow(sc, "C680_AP_FD_R"));
        return C680PfdReadout.Rows(FmaStateRows, autopilot, C680PfdReadout.NeedleRows(needles));
    }

    /// <summary>Output Alt+P: the PFD readout window, reused while open. Its needles follow the Crew Seat's PFD at each read.</summary>
    private void ShowPfdReadout(SimConnectManager sc)
        => ShowWindow("pfdReadout", () => new Forms.Citation680.C680PfdReadoutForm(
            "Citation Sovereign+ PFD readout", () => PfdReadoutRowsAsync(sc)));
}
