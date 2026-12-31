using MSFSBlindAssist.Services.Volanta;

namespace VirtualPilot.Approach;

enum ApproachAircraftKind { Jet, Light, C680, Da40Xls, Da40Ng }

static class ApproachAircraftSpecs
{
    /// <summary>
    /// TAS, the angle of attack it trims at (pitch − flight path), the flight-path lag, and the
    /// pilot's roll and pitch rates. The jet is an airliner on approach speed with autothrust; the
    /// light aircraft a C172 or DA40 on final. The C680 (2026-12-13) is measured from its eight recorded
    /// approaches (<see cref="C680Model"/>); its trim angle here is the model's at its approach speed. The two DA40s
    /// (2026-12-30) make lift instead (<see cref="Da40Model"/>); the lag here is only what a scripted descent leads by.
    /// </summary>
    public static (double TasKt, double AlphaTrimDeg, double TauGammaS, double RollRateDegS, double PitchRateDegS) For(ApproachAircraftKind kind)
        => kind switch
        {
            ApproachAircraftKind.Jet => (140, 5.0, 2.5, 5, 2),
            ApproachAircraftKind.C680 => (C680Model.ApproachTasKt, C680Model.AlphaDeg(C680Model.ApproachTasKt), C680Model.TauGammaS, 5, 3),
            ApproachAircraftKind.Da40Xls => (Da40Model.Xls.VrefKt, Da40Model.Xls.LevelAlphaDeg(Da40Model.Xls.VrefKt, 1), 0.4, 10, 4),
            ApproachAircraftKind.Da40Ng => (Da40Model.Ng.VrefKt, Da40Model.Ng.LevelAlphaDeg(Da40Model.Ng.VrefKt, 1), 0.4, 10, 4),
            _ => (65, 4.0, 1.5, 10, 4),
        };
}

/// <summary>
/// The Skyward Citation Sovereign+ as its eight recorded approaches flew it (visual_guidance_flight.log, 2026-12-07 to
/// 2026-12-13, 5,234 steady frames from 3 to 400 ft of wheel height; the fit in docs/virtual-pilot.md, "The C680 flare"):
/// the angle of attack it trims at falls with the speed as lift does, α = −3.35° + 64,562 / V² (V the ground speed, kt;
/// residual 0.67°); the flight path follows pitch − α with a 2.0 s lag (the best fit of 5 s windows, 2.0 to 2.5 s about
/// equally good); in the flare, at idle, it slows 1.5 kt/s (the median of the four idle floats recorded, 1.37 to 1.80);
/// the pilot pitched at about 3°/s (KJFK 13L, 2026-12-13). Unlike the jet and the light aircraft, whose speed is held to
/// touchdown, it slows in the flare, so holding an attitude it sinks more as it slows, as an aircraft at idle does.
/// </summary>
static class C680Model
{
    public const double Alpha0Deg = -3.35, LiftK = 64562.0, TauGammaS = 2.0, IdleDecelKtS = 1.5, ApproachTasKt = 106.0;

    /// <summary>The angle of attack (pitch − flight path) it flies at at this speed.</summary>
    public static double AlphaDeg(double tasKt) => Alpha0Deg + LiftK / (Math.Max(tasKt, 50.0) * Math.Max(tasKt, 50.0));
}

/// <summary>
/// One frame of what MainForm feeds visual guidance, in SimConnect's own conventions: pitch is
/// nose-down positive and bank left-positive, both in radians, and headings are magnetic degrees.
/// <paramref name="VsFpm"/> is VERTICAL SPEED, on the DA40 its slow indicator's reading
/// (<see cref="Da40Model.IndicatedVsLagS"/>); <paramref name="VerticalVelocityFpm"/> is VELOCITY WORLD Y, the aircraft's own.
/// </summary>
readonly record struct VgSimFrame(double Lat, double Lon, double AltMslFt, double HeadingMagDeg, double GroundTrackMagDeg, double GroundTrackTrueDeg,
    double GsKt, double VsFpm, double AglFt, double PitchRad, double BankRad, double AlphaRad, bool OnGround = false,
    double VerticalVelocityFpm = double.NaN, double IasKt = double.NaN);

/// <summary>
/// A point-mass aircraft. Bank sets the turn rate (g·tan φ / V); pitch sets the flight path
/// through a first-order lag, at a fixed trim angle of attack; speed is held (autothrust); the
/// wind is constant; the terrain is flat at the runway's elevation. No ground effect.
/// </summary>
sealed class ApproachAircraft
{
    private const double G = 9.80665, MsPerKt = 1852.0 / 3600.0, FpmPerKt = 101.269;

    private readonly ApproachRunway _rwy;
    private readonly double _alphaTrimDeg, _tauGammaS;
    private readonly bool _speedLift;   // the C680: the angle of attack follows the speed (C680Model)
    private bool _idle;
    private readonly Da40Model? _da40;
    private double _idleS, _flownS, _indicatedVs;

    /// <summary>The DA40's weight over the recorded one (1: as flown).</summary>
    public double WeightFactor { get; init; } = 1.0;

    /// <summary>The DA40's true over its indicated airspeed: 1 at sea level, about 1.1 at KABQ.</summary>
    public double TasPerIas { get; init; } = 1.0;

    /// <summary>The DA40's headwind swings this many knots either way every 6 s: the wing and the airspeed indicator feel it.</summary>
    public double GustIasKt { get; init; }

    /// <summary>The datum's height above the wheels, for the DA40's ground effect.</summary>
    public double DatumToWheelsFt { get; init; }

    /// <summary>The indicated airspeed, kt (the DA40; the others' is their TAS).</summary>
    public double IasKt => _tasKt / TasPerIas + GustIasKt * Math.Sin(2 * Math.PI * _flownS / 6.0);

    /// <summary>Trims a DA40 for its own weight and airspeed on the flight path it starts on; no effect on the others.</summary>
    public void TrimAtStart()
    {
        if (_da40 == null) return;
        AlphaDeg = _da40.LevelAlphaDeg(IasKt, WeightFactor);
        PitchDeg = AlphaDeg + GammaDeg;
        _indicatedVs = VsFpm;
    }

    /// <summary>The C680 or DA40 model's thrust to idle (the flare): from the next step it slows. No effect on the jet and the light aircraft, whose speed is held.</summary>
    public void Idle() { if (_speedLift || _da40 != null) _idle = true; }

    /// <summary>
    /// The flare trainer's power key: back to the approach power the recordings flew the final with, which holds the
    /// speed (the model's only other thrust state). It does not accelerate or climb: the recordings fit no more.
    /// </summary>
    public void ApproachPower() => _idle = false;

    /// <summary>Whether the C680 model is at idle (slowing <see cref="C680Model.IdleDecelKtS"/>).</summary>
    public bool AtIdle => _idle;

    // The angle of attack it flies at now: the kind's fixed trim, or the C680's at its speed.
    private double AlphaNowDeg => _speedLift ? C680Model.AlphaDeg(_tasKt) : _alphaTrimDeg;
    private double _tasKt;
    private readonly double _windToTrueDeg, _windKt;

    public double Lat { get; private set; }
    public double Lon { get; private set; }
    public double AltMslFt { get; private set; }
    public double HeadingTrueDeg { get; private set; }
    public double TrackTrueDeg { get; private set; }
    public double GsKt { get; private set; }
    public double VsFpm { get; private set; }
    public double BankStdDeg { get; private set; }
    public double PitchDeg { get; private set; }
    public double GammaDeg { get; private set; }
    public double AlphaDeg { get; private set; }
    /// <summary>
    /// The datum's height above the sim's own ground: flat, <see cref="GroundBelowThresholdFt"/> under the threshold's
    /// navdata elevation (ENGM 01L's runway lies 14.4 ft under it in MSFS 2020), at it by default.
    /// </summary>
    public double AglFt => AltMslFt - (_rwy.Runway.ThresholdElevation - GroundBelowThresholdFt);
    public double TasKt => _tasKt;

    /// <summary>How far the sim's ground lies under the threshold's navdata elevation, ft (a scenario's <c>GroundBelowFt</c>).</summary>
    public double GroundBelowThresholdFt { get; init; }

    /// <summary>The bank this aircraft needs to fly straight, degrees, right wing down + (a scenario's <c>BankToFlyStraightDeg</c>): a propeller's
    /// pull, a rudder out of trim. The DA40 NG flew its finals at KABQ 08 straight at about 0.4° left (2026-12-30).</summary>
    public double BankToFlyStraightDeg { get; init; }

    /// <summary>How much more the sim's magnetic track and heading read than the navdata's magnetic course has them, degrees (a scenario's
    /// <c>MagneticReadsMoreDeg</c>): the two use different variation tables. Measured −0.25 at KABQ 08 and +0.35 at ESGG 21.</summary>
    public double MagneticReadsMoreDeg { get; init; }

    /// <summary>The wheels on the runway (a bounce scenario's ground roll): SIM ON GROUND as visual guidance reads it.</summary>
    public bool OnGround { get; private set; }

    /// <summary>Puts the wheels on the runway: level, the datum <paramref name="datumToWheelsFt"/> above the ground.</summary>
    public void TouchDown(double datumToWheelsFt)
    {
        OnGround = true;
        GammaDeg = 0;
        AltMslFt = _rwy.Runway.ThresholdElevation - GroundBelowThresholdFt + datumToWheelsFt;
        UpdateVelocity();
    }

    /// <summary>Leaves the runway climbing at <paramref name="gammaDeg"/> (a bounce).</summary>
    public void LiftOff(double gammaDeg)
    {
        OnGround = false;
        GammaDeg = gammaDeg;
        UpdateVelocity();
    }

    /// <summary>Rolls <paramref name="dt"/> seconds along the ground track on the runway, wings level; the pitch is the pilot's.</summary>
    public void Roll(double dt, double pitchDeg)
    {
        PitchDeg = pitchDeg;
        BankStdDeg = 0;
        AlphaDeg = PitchDeg;
        (Lat, Lon) = VolantaTrafficCalculator.Project(Lat, Lon, TrackTrueDeg, GsKt * dt / 3600.0);
    }

    /// <summary>The pilot slowing down (<see cref="ApproachSlowing"/>); the next <see cref="Step"/> flies at it.</summary>
    public void SetTas(double tasKt) => _tasKt = tasKt;

    /// <param name="tasKt">Overrides the kind's TAS (the speed scenarios).</param>
    /// <param name="gammaDeg">The flight path it starts on, already settled (0 = level).</param>
    /// <param name="bankStdDeg">The bank it starts with, right wing down positive (a press in a turn).</param>
    public ApproachAircraft(ApproachAircraftKind kind, ApproachRunway rwy, double lat, double lon, double altMslFt,
        double headingTrueDeg, double windFromTrueDeg, double windKt, double? tasKt = null, double gammaDeg = 0.0,
        double bankStdDeg = 0.0)
    {
        BankStdDeg = bankStdDeg;
        var spec = ApproachAircraftSpecs.For(kind);
        _rwy = rwy;
        _tasKt = tasKt ?? spec.TasKt;
        _speedLift = kind == ApproachAircraftKind.C680;
        _da40 = Da40Model.For(kind);
        _alphaTrimDeg = _speedLift ? C680Model.AlphaDeg(tasKt ?? spec.TasKt) : spec.AlphaTrimDeg;
        _tauGammaS = spec.TauGammaS;
        _windToTrueDeg = ApproachRunways.Norm(windFromTrueDeg + 180);
        _windKt = windKt;
        Lat = lat; Lon = lon; AltMslFt = altMslFt;
        HeadingTrueDeg = ApproachRunways.Norm(headingTrueDeg);
        GammaDeg = gammaDeg;
        PitchDeg = _alphaTrimDeg + gammaDeg;
        AlphaDeg = _alphaTrimDeg;
        UpdateVelocity();
    }

    /// <summary>Flies <paramref name="dt"/> seconds at the attitude given; the pilot model owns how fast the attitude changes.</summary>
    public void Step(double dt, double bankStdDeg, double pitchDeg)
    {
        BankStdDeg = bankStdDeg;
        PitchDeg = pitchDeg;

        double turnRateRad = G * Math.Tan((BankStdDeg - BankToFlyStraightDeg) * Math.PI / 180) / (_tasKt * MsPerKt);
        HeadingTrueDeg = ApproachRunways.Norm(HeadingTrueDeg + turnRateRad * 180 / Math.PI * dt);

        if (_da40 != null) StepDa40(_da40, dt);
        else
        {
            if (_idle) _tasKt = Math.Max(50.0, _tasKt - C680Model.IdleDecelKtS * dt);
            GammaDeg += ((PitchDeg - AlphaNowDeg) - GammaDeg) / _tauGammaS * dt;
        }
        AlphaDeg = PitchDeg - GammaDeg;

        UpdateVelocity();
        AltMslFt += VsFpm / 60.0 * dt;
        double lat0 = Lat, lon0 = Lon;
        (Lat, Lon) = VolantaTrafficCalculator.Project(Lat, Lon, TrackTrueDeg, GsKt * dt / 3600.0);

        // Wings level is a great circle, whose true bearing turns with the convergence of the
        // meridians (Δλ·sin φ). Holding a constant true heading instead flies a rhumb line, about
        // 40 ft off an east-west centreline at 40° N in 7.5 nm (the great-circle self-test).
        double dLon = ((Lon - lon0) % 360 + 540) % 360 - 180;
        HeadingTrueDeg = ApproachRunways.Norm(HeadingTrueDeg + dLon * Math.Sin((lat0 + Lat) / 2 * Math.PI / 180));
        UpdateVelocity();
    }

    // The DA40: lift turns the flight path; at idle its drag slows it and the descent gives some speed back.
    private void StepDa40(Da40Model model, double dt)
    {
        _flownS += dt;
        double v = _tasKt * MsPerKt, gamma = GammaDeg * Math.PI / 180;
        double lift = model.LiftOverWeight(PitchDeg - GammaDeg, IasKt, WeightFactor, AglFt - DatumToWheelsFt);
        GammaDeg += G / v * (lift * Math.Cos(BankStdDeg * Math.PI / 180) - Math.Cos(gamma)) * 180 / Math.PI * dt;
        if (_idle)
        {
            _idleS += dt;
            double powerGone = 1 - Math.Exp(-_idleS / Da40Model.PowerDecayS);
            _tasKt = Math.Max(35.0, _tasKt - G * (Da40Model.IdleDragOverWeight + Math.Sin(gamma)) * powerGone / MsPerKt * dt);
        }
        _indicatedVs += (VsFpm - _indicatedVs) * (1 - Math.Exp(-dt / Da40Model.IndicatedVsLagS));
    }

    // The air vector is the TAS along the true heading; the wind adds to it.
    private void UpdateVelocity()
    {
        double h = HeadingTrueDeg * Math.PI / 180, w = _windToTrueDeg * Math.PI / 180;
        double east = _tasKt * Math.Sin(h) + _windKt * Math.Sin(w);
        double north = _tasKt * Math.Cos(h) + _windKt * Math.Cos(w);
        GsKt = Math.Sqrt(east * east + north * north);
        TrackTrueDeg = ApproachRunways.Norm(Math.Atan2(east, north) * 180 / Math.PI);
        VsFpm = _tasKt * Math.Sin(GammaDeg * Math.PI / 180) * FpmPerKt;
    }

    public VgSimFrame ToSimFrame()
    {
        double magVar = _rwy.Airport.MagVar - MagneticReadsMoreDeg;
        return new VgSimFrame(Lat, Lon, AltMslFt,
            ApproachRunways.Norm(HeadingTrueDeg - magVar), ApproachRunways.Norm(TrackTrueDeg - magVar), TrackTrueDeg,
            GsKt, _da40 != null ? _indicatedVs : VsFpm, AglFt,
            PitchRad: -PitchDeg * Math.PI / 180, BankRad: -BankStdDeg * Math.PI / 180, AlphaRad: AlphaDeg * Math.PI / 180,
            OnGround: OnGround, VerticalVelocityFpm: VsFpm, IasKt: IasKt);
    }
}
