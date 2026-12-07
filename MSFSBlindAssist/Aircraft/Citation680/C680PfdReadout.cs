using System.Globalization;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// What the deviation rows of the output Alt+P PFD readout are built from, read on request: the active nav source
/// of the crew seat's PFD (<c>L:WTGarmin_Nav_ActiveNavSource:n</c> through its mirror; 0 Nav1, 1 Nav2, 2 Gps1, 3 Gps2),
/// then that source's own values. A NAV source: <c>NAV HAS NAV</c>, <c>NAV HAS LOCALIZER</c>, <c>NAV HAS GLIDE SLOPE</c>,
/// <c>NAV CDI</c> (-127 to 127) and <c>NAV GLIDE SLOPE ERROR</c> (degrees) of that receiver. An FMS source: <c>GPS IS
/// ACTIVE FLIGHT PLAN</c>, then what the G3000's GpsSynchronizer (msfssdk.js, run by its MFD) writes: <c>GPS WP CROSS
/// TRK</c> and <c>GPS CDI SCALING</c>, <c>GPS HAS GLIDEPATH</c>, <c>GPS VERTICAL ERROR</c> and <c>GPS GSI SCALING</c>, all
/// in metres. Null is a value not read.
/// </summary>
public sealed record C680NavNeedles(
    double? Source,
    bool? HasNav = null, bool? HasLocalizer = null, bool? HasGlideslope = null,
    double? Cdi = null, double? GlideslopeErrorDeg = null,
    bool? FmsActive = null, double? CrossTrackM = null, double? CdiScaleM = null,
    bool? HasGlidepath = null, double? VerticalErrorM = null, double? GsiScaleM = null);

/// <summary>
/// The output Alt+P PFD readout's rows: the FMA rows (<see cref="C680FmaSpeech.Rows"/>), the autopilot line, then the
/// localizer (or course) and glideslope (or glidepath) pointers in dots, as the 737's and 757's PFD windows word them.
/// Pure, so the words and the scaling are pinned by tests; invariant culture.
/// <para>
/// The scaling is the WT G3000's own (PFD.js and garminsdk.js, MSFS 2020 package 2026-12): a NAV source's lateral
/// deviation is <c>NAV CDI / 127</c> and its vertical one <c>-NAV GLIDE SLOPE ERROR / 0.7</c>
/// (NavRadioNavSource.updateLateralDeviation / updateVerticalDeviation); an FMS source's lateral one is
/// <c>-xtk / cdi scale</c> and its glidepath <c>deviation / gsi scale</c> (GpsNavSource), which the GPS SimVars carry
/// sign-flipped (GpsSynchronizer.onXtkChanged / onGpDeviationChanged write <c>-xtk</c> and <c>-deviation</c>). On every
/// scale the PFD draws two dots each side with full scale (1.0) on the second (the HSI rose's dots at 32 and 64 px with
/// <c>--hsi-course-needle-deviation-full</c> 64 px; the HSI map's at 35.6 and 71.2 px with full scale 71 px; the VDI's at
/// 0.5 and 1.0), and holds a pointer at 1.25, its edge (ActiveNavNeedle maxCdiDeflection 1.25, the map's clamp 89 px,
/// VerticalDeviationIndicator.SCALE_MAX 1.25). A positive lateral deviation draws the pointer right; a positive vertical
/// one draws it above the centre.
/// </para>
/// </summary>
public static class C680PfdReadout
{
    /// <summary>Dots per full-scale deviation: the PFD's second dot is full scale.</summary>
    public const double DotsPerFullScale = 2.0;

    /// <summary>Where the PFD holds a pointer, in full-scale units: past it the pointer sits at the scale's edge.</summary>
    public const double EdgeFullScale = 1.25;

    /// <summary>NAV CDI's full-scale value (msfssdk/garminsdk: "the NAV CDI simvar holds the deviation as a range from -127 to 127").</summary>
    public const double CdiFullScale = 127.0;

    /// <summary>The glideslope's full-scale error in degrees (garminsdk NavRadioNavSource.updateVerticalDeviation).</summary>
    public const double GlideslopeFullScaleDeg = 0.7;

    /// <summary>A GPS distance or scale past this many metres is not a value the G3000 wrote (an unset SimVar reads garbage).</summary>
    private const double SaneMetres = 1.0e7;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The window's rows: the FMA rows, the autopilot line, then the needle rows.</summary>
    public static IReadOnlyList<string> Rows(IReadOnlyList<string> fmaRows, string autopilotRow, IReadOnlyList<string> needleRows)
        => fmaRows.Append(autopilotRow).Concat(needleRows).ToList();

    /// <summary>
    /// "Autopilot: AP, YD, FD": what the GMC's AP, YD and flight director buttons show engaged, as the DA40's PFD row
    /// and the 737's AFDS column. "FD" for both directors, "FD left" or "FD right" for one; "none" with nothing on;
    /// "not yet read" before any of the four is delivered.
    /// </summary>
    public static string AutopilotRow(double? ap, double? yd, double? fdLeft, double? fdRight)
    {
        if (ap == null && yd == null && fdLeft == null && fdRight == null) return "Autopilot: not yet read";
        static bool On(double? v) => v is > 0.5;
        var parts = new List<string>();
        if (On(ap)) parts.Add("AP");
        if (On(yd)) parts.Add("YD");
        if (On(fdLeft) && On(fdRight)) parts.Add("FD");
        else if (On(fdLeft)) parts.Add("FD left");
        else if (On(fdRight)) parts.Add("FD right");
        return "Autopilot: " + (parts.Count > 0 ? string.Join(", ", parts) : "none");
    }

    /// <summary>The lateral row then the vertical row, for the source the reading names.</summary>
    public static IReadOnlyList<string> NeedleRows(C680NavNeedles n)
    {
        int? source = n.Source is { } s && double.IsFinite(s) ? (int)Math.Round(s) : null;
        return source switch
        {
            0 or 1 => NavRows(n, source.Value + 1),
            2 or 3 => FmsRows(n),
            _ => new[] { "Navigation source: not available" },
        };
    }

    /// <summary>The PFD's name for a NAV source: "LOC1" on a localizer, "VOR1" on a station, "NAV1" with no signal.</summary>
    public static string NavSourceName(int receiver, bool? hasNav, bool? hasLocalizer)
        => (hasLocalizer == true ? "LOC" : hasNav == true ? "VOR" : "NAV") + receiver.ToString(Inv);

    private static IReadOnlyList<string> NavRows(C680NavNeedles n, int receiver)
    {
        string name = NavSourceName(receiver, n.HasNav, n.HasLocalizer);
        string kind = n.HasLocalizer == true ? "Localizer" : "Course";
        string lateral = n.HasNav == false ? $"{kind}, {name}: no signal"
            : n.HasNav == true && n.Cdi is { } cdi && double.IsFinite(cdi) && Math.Abs(cdi) <= CdiFullScale * 2
                ? $"{kind}, {name}: pointer {Pointer(cdi / CdiFullScale, vertical: false)}"
                : $"{kind}, {name}: not available";
        string vertical = n.HasGlideslope == false ? "No glideslope"
            : n.HasGlideslope == true && n.GlideslopeErrorDeg is { } err && double.IsFinite(err) && Math.Abs(err) < 90
                ? $"Glideslope: pointer {Pointer(-err / GlideslopeFullScaleDeg, vertical: true)}"
                : "Glideslope: not available";
        return new[] { lateral, vertical };
    }

    private static IReadOnlyList<string> FmsRows(C680NavNeedles n)
    {
        string lateral = n.FmsActive == false ? "Course, FMS: no active flight plan"
            : n.FmsActive == true && Metres(n.CdiScaleM) is { } scale && scale > 0 && Metres(n.CrossTrackM) is { } xtk
                ? $"Course, FMS: pointer {Pointer(xtk / scale, vertical: false)}"
                : "Course, FMS: not available";
        string vertical = n.HasGlidepath == false ? "No glidepath"
            : n.HasGlidepath == true && Metres(n.GsiScaleM) is { } gsi && gsi > 0 && Metres(n.VerticalErrorM) is { } err
                ? $"Glidepath: pointer {Pointer(-err / gsi, vertical: true)}"
                : "Glidepath: not available";
        return new[] { lateral, vertical };
    }

    private static double? Metres(double? v) => v is { } x && double.IsFinite(x) && Math.Abs(x) < SaneMetres ? x : null;

    /// <summary>
    /// Where a pointer sits for a deviation in full-scale units: "0.4 dots right", "1.2 dots below", "centred", or "at
    /// the right edge" once the PFD holds it there. Tenths of a dot, as the 737 and 757 say them.
    /// </summary>
    public static string Pointer(double fullScale, bool vertical)
    {
        if (Math.Abs(fullScale) >= EdgeFullScale)
            return "at the " + (vertical ? (fullScale > 0 ? "top" : "bottom") : (fullScale > 0 ? "right" : "left")) + " edge";
        double dots = Math.Round(fullScale * DotsPerFullScale, 1, MidpointRounding.AwayFromZero);
        if (dots == 0) return "centred";
        string side = vertical ? (dots > 0 ? "above" : "below") : (dots > 0 ? "right" : "left");
        return $"{Math.Abs(dots).ToString("0.0", Inv)} dots {side}";
    }
}
