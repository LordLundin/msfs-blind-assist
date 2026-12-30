namespace VirtualPilot.Approach;

/// <summary>
/// The COWS DA40 in landing flaps as its recorded approaches flew it (visual_guidance_flight.log, KABQ 08, 2026-12-30; the
/// fit in docs/virtual-pilot.md, "The DA40 flare"). It makes lift, where the other kinds follow a fixed lag: level flight
/// needs α = <paramref name="ZeroLiftDeg"/> + <paramref name="LiftK"/> × weight / IAS², and lift over weight, less the
/// path's own cosine, turns the flight path at g / V. At idle its drag slows it (<see cref="IdleDragOverWeight"/>) and the
/// descent gives some of the speed back.
/// <list type="bullet">
/// <item>XLS: −5.06° + 28,893 / IAS² (233 s, 68 to 83 kt, about 2,350 lb; residual 0.16°). The package's own lift table
/// gives a slope of 28,100 at that weight. Fed the pitch of the landing at 13:34:00, the model stays within 1.0 ft RMS of
/// the recorded height for its last 10 s.</item>
/// <item>NG: −7.05° + 41,269 / IAS² (155 s of its finals, 78 to 98 kt; residual 0.05°), 0.3 ft RMS over its flare. The
/// package's table gives about −6.1°: with so few speeds the zero-lift angle is good to about a degree.</item>
/// </list>
/// </summary>
sealed record Da40Model(double ZeroLiftDeg, double LiftK, double VrefKt)
{
    public static readonly Da40Model Xls = new(-5.06, 28893, 73.0);
    public static readonly Da40Model Ng = Anchored(new(-7.05, 41269, 77.0));

    // VP_DA40NG_ZERO=<degrees> flies the NG with another zero-lift angle and the same level attitude at Vref: how much its
    // thin fit matters to a profile (−6.1 is the package's own table).
    private static Da40Model Anchored(Da40Model fit)
        => double.TryParse(Environment.GetEnvironmentVariable("VP_DA40NG_ZERO"), System.Globalization.NumberStyles.Float,
               System.Globalization.CultureInfo.InvariantCulture, out double zero)
            ? fit with { ZeroLiftDeg = zero, LiftK = (fit.LevelAlphaDeg(fit.VrefKt, 1) - zero) * fit.VrefKt * fit.VrefKt } : fit;

    public static Da40Model? For(ApproachAircraftKind kind) => kind switch
    {
        ApproachAircraftKind.Da40Xls => Xls,
        ApproachAircraftKind.Da40Ng => Ng,
        _ => null,
    };

    /// <summary>Drag less idle thrust, over weight, in landing flaps: 0.131, 0.143 and 0.143 on the three recorded flares (62 to 75 kt).</summary>
    public const double IdleDragOverWeight = 0.137;

    /// <summary>The power dies away over about this long once the lever is closed (2,400 to 1,260 rpm in 2.5 s, 13:33:53).</summary>
    public const double PowerDecayS = 1.0;

    /// <summary>Ground effect: this much more lift at the wheels, fading with the height (the package's table gives 1.08; the recorded flares fit 6 ft).</summary>
    public const double GroundEffectLift = 0.08, GroundEffectHeightFt = 6.0;

    /// <summary>
    /// VERTICAL SPEED is the vertical speed indicator's reading, a first-order lag this long behind the aircraft: the
    /// package sets vertical_speed_time_constant = 0.12, and the DA40's nine recorded stretches fit 8.4 s to 1 to 5 fpm.
    /// The A350's, recorded the same way, is 1.1 s.
    /// </summary>
    public const double IndicatedVsLagS = 1.0 / 0.12;

    /// <summary>The angle of attack that holds level flight out of ground effect at this airspeed and weight (1: as flown).</summary>
    public double LevelAlphaDeg(double iasKt, double weight)
        => ZeroLiftDeg + LiftK * weight / (Math.Max(iasKt, 30.0) * Math.Max(iasKt, 30.0));

    /// <summary>Lift over weight at this angle of attack, airspeed, weight and wheel height.</summary>
    public double LiftOverWeight(double alphaDeg, double iasKt, double weight, double wheelFt)
        => (alphaDeg - ZeroLiftDeg) / (LevelAlphaDeg(iasKt, weight) - ZeroLiftDeg)
           * (1 + GroundEffectLift * Math.Exp(-Math.Max(wheelFt, 0) / GroundEffectHeightFt));
}
