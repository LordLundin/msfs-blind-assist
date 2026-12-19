using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Utils;
using MSFSBlindAssist.Utils.Logging;

namespace VirtualPilot.Approach;

/// <summary>
/// The `flare` mode (docs/virtual-pilot.md, "Flare trainer"): the pilot flies the C680 model's last 100 to 200 ft by
/// ear, in real time, with their own game controller (<see cref="GameControllerInput"/>: the stick commands pitch and
/// roll rates, <see cref="StickMapping"/>) or the keyboard, against the REAL visual guidance: its own tone (the pilot's saved tone
/// settings, on the saved output device) and its own lines, spoken through the app's own announcer (the screen
/// reader through Prism, or Windows speech, as the saved announcement mode says). At touchdown it says the landing
/// rate, where the wheels came down and how the nose followed the cue over the last 50 ft, against the harness's ear
/// pilot flying the same start. One <c>TRY|…</c> line per try goes to <c>flare_trainer.log</c> and visual guidance's
/// flight recording (VP-2) to <c>flare_trainer_flight.log</c>, both in the app's logs folder.
/// A window, not a console: key releases (a held key ramps) and the announcer's queue timer need a message loop.
/// </summary>
sealed class FlareTrainer : Form
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const double Fps = 30.0, MaxTryS = 120.0, MaxPitchDeg = 20.0, MinPitchDeg = -10.0, MaxBankDeg = 30.0;
    private static readonly LogChannel TryLog = Log.Channel("flare_trainer");
    private static readonly LogChannel FlightLog = Log.Channel("flare_trainer_flight");

    /// <summary>One start the pilot can pick: a harness scenario, flown from its start state by the pilot.</summary>
    private sealed record Start(string Name, string HarnessScenario, string About)
    {
        public ApproachScenario Scenario = null!;
        public (double Fpm, double WorstDeg)? EarPilot;
    }

    // The three starts the pilot picks from, each a harness scenario's start state (ApproachScenarios). The person flies
    // every frame from the start; a scenario's scripted descent is not flown for them, only its pull (the balloon). The
    // ear pilot's reference flies the scenario as the harness does (the fast final: 1,000 fpm held to the flare, as at KMIA).
    private readonly List<Start> _starts = BuildStarts();

    private static List<Start> BuildStarts()
    {
        var starts = new List<Start>
        {
            new("Normal final", "ENGM-C680-ear-d0.5", "on the path, the speed the C680 flew at Oslo"),
            new("Fast final", "KMIA-C680-fast-ear-d0.5", "high and fast, as flown at Miami"),
            new("Balloon", "ENGM-C680-pull7-d0.5", "a normal final; at the flare the nose is pulled up for you, then you have it"),
        };
        var all = ApproachScenarios.All();
        foreach (var s in starts)
        {
            var sc = all.FirstOrDefault(x => x.Name == s.HarnessScenario)
                ?? throw new InvalidOperationException($"no harness scenario {s.HarnessScenario}");
            // The ear pilot follows by ear in the reference; the trainer's own pilot is the person.
            s.Scenario = sc with { EarPilot = true };
        }
        return starts;
    }

    private readonly ScreenReaderAnnouncer _announcer;
    private readonly bool _headless;   // `flare --selftest`: no tone, no logs, the frames flown by Check
    private readonly TextBox _text;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 10 };
    private readonly Stopwatch _clock = new();

    private readonly KeyRamp _noseUp, _noseDown, _bankLeft, _bankRight;
    private bool _invertPitchKeys;
    private int _startIndex;

    // The game controller (GameControllerInput): its stick commands pitch and roll rates (StickMapping), its throttle
    // the power (ThrottleLever). Looked for at start, and again whenever Windows says a device came or went.
    private GameControllerInput? _input;
    private readonly System.Windows.Forms.Timer _inputTimer = new() { Interval = 250 };
    private readonly RateResponse _pitchRate = new(StickMapping.PitchRateFullDegS, StickMapping.PitchResponseS);
    private readonly RateResponse _rollRate = new(StickMapping.RollRateFullDegS, StickMapping.RollResponseS);
    private readonly ThrottleLever _lever = new();
    private StickReading? _stick;
    private readonly Stopwatch _connectedFor = new();
    private bool _centreChecked, _scanSoon;
    private int _scanTicks;
    private readonly FlareTrainerPrefs _prefs;
    private string _lastResult = "No try flown yet.";

    // The try in progress.
    private VisualGuidanceManager? _vg;
    private ApproachAircraft? _ac;
    private VisualGuidanceProfile? _profile;
    private Start? _start;
    private bool _flying;
    private double _t, _leadInS, _pitch, _bank;
    private double? _flareAt;
    private double _measureFromS;   // the following counts from here: after a balloon's hand-back and its grace
    private bool _pullAnnounced, _powerAdded;
    private double _flareStartWheelFt = double.NaN, _minWheelSinceFlare = double.PositiveInfinity, _maxBalloonFt;
    private FlareFollowStats _stats = new();

    public FlareTrainer(ScreenReaderAnnouncer announcer, bool headless = false)
    {
        _announcer = announcer;
        _headless = headless;
        var spec = ApproachAircraftSpecs.For(ApproachAircraftKind.C680);
        // Taps a quarter degree; held, up to the pitch and roll rates the C680 was flown at (ApproachAircraftSpecs).
        _noseUp = new KeyRamp(0.25, spec.PitchRateDegS);
        _noseDown = new KeyRamp(0.25, spec.PitchRateDegS);
        _bankLeft = new KeyRamp(1.0, spec.RollRateDegS);
        _bankRight = new KeyRamp(1.0, spec.RollRateDegS);
        _prefs = headless ? new FlareTrainerPrefs() : FlareTrainerPrefs.Load();
        _invertPitchKeys = _prefs.InvertArrows;

        Text = "Flare trainer";
        KeyPreview = true;
        Width = 700; Height = 400;
        _text = new TextBox
        {
            Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical,
            AccessibleName = "Flare trainer results",
        };
        Controls.Add(_text);
        _announcer.AddGuidanceCueHolder(() => _vg?.HoldsFlareCuePriority == true);
        _timer.Tick += (_, _) => Tick();
        _inputTimer.Tick += (_, _) => InputTick();
        Shown += (_, _) =>
        {
            if (!_headless)
            {
                _input = new GameControllerInput(Handle);
                _input.TryConnect();
                if (_input.Connected) _connectedFor.Restart();
                _inputTimer.Start();
            }
            string intro = ControllerLine() + " " + KeyList();
            _announcer.Announce(intro);
            AppendText(intro);
        };
        Deactivate += (_, _) => ReleaseKeys();
        FormClosing += (_, _) => StopTry(announce: false);
        FormClosed += (_, _) => { _inputTimer.Stop(); _input?.Dispose(); _input = null; };
    }

    // What flies the aircraft: the controller by name, or the arrows.
    private string ControllerLine()
    {
        if (_input is not { Connected: true }) return "No game controller found: the arrow keys fly. Plug one in at any time.";
        string throttle = _input.HasThrottle ? " Its throttle sets the power: forward half approach power, back half idle." : "";
        return $"Using {_input.Name}. The stick moves the nose and the wings as in the aircraft: hold it back and the nose keeps rising; let go and it stays where it is.{throttle}";
    }

    private string KeyList()
    {
        string starts = string.Join(", ", _starts.Select((s, i) => $"{i + 1}, {s.Name.ToLowerInvariant()}"));
        string tap = _noseUp.TapStepDeg.ToString("0.##", Inv);
        return "Flare trainer, the Citation C680 with visual guidance's own tone and calls. "
             + $"Up arrow raises the nose, down arrow lowers it: a tap moves it {tap} of a degree, holding keeps it moving, faster the longer you hold. "
             + "Left and right arrows bank. "
             + "T switches between approach power and idle. At the flare the power goes to idle by itself. Approach power holds the speed where it is; the nose sets the climb or sink. "
             + $"Space or Enter starts a try. Pick the start with {starts}. "
             + "F says visual guidance's status, P says pitch, height and speed. R repeats the last result. C says the game controller and where its stick and throttle are. "
             + "I swaps the up and down arrows. Shift I reverses the stick's pitch. Shift T reverses the throttle. These three are kept for next time. "
             + "F1 says these keys again. Escape quits.";
    }

    // ---- The game controller ----------------------------------------------------------------------------------

    // Windows says a device came or went: look for a controller on the next input tick.
    protected override void WndProc(ref Message m)
    {
        const int WM_DEVICECHANGE = 0x0219;
        if (m.Msg == WM_DEVICECHANGE) _scanSoon = true;
        base.WndProc(ref m);
    }

    // Four times a second: find a controller when there is none (every two seconds, or at once on a device change),
    // say a lost one, and check the stick's centre once, half a second after it is found.
    private void InputTick()
    {
        if (_input == null) return;
        if (!_input.Connected)
        {
            if (!_scanSoon && ++_scanTicks < 8) return;
            _scanSoon = false; _scanTicks = 0;
            if (!_input.TryConnect()) return;
            _connectedFor.Restart();
            _centreChecked = false;
            _lever.Rebase(null);
            _announcer.Announce(ControllerLine());
            return;
        }
        if (!_flying) ReadStick();
        if (!_centreChecked && _stick is { } s && _connectedFor.Elapsed.TotalSeconds >= 0.5)
        {
            _centreChecked = true;
            if (StickMapping.OffCentreNote(s.PitchAft, s.RollRight) is { } note) _announcer.Announce(note);
        }
    }

    private void ReadStick()
    {
        if (_input == null) return;
        string? name = _input.Name;
        _stick = _input.Read(out bool lost);
        if (!lost) return;
        _stick = null;
        _pitchRate.Reset(); _rollRate.Reset();
        _announcer.Announce($"{name} disconnected. The arrow keys fly.");
    }

    // The stick's pitch, aft positive (nose up), reversed by Shift I.
    private double StickPitch => _stick is { } s ? StickMapping.Deflection(_prefs.InvertStickPitch ? -s.PitchAft : s.PitchAft) : 0;
    private double StickRoll => _stick is { } s ? StickMapping.Deflection(s.RollRight) : 0;
    private double? ThrottleForward => _stick is { Throttle: double t } ? ThrottleLever.ForwardFrac(t, _prefs.ReverseThrottle) : null;

    // The power the throttle lever asks for, during a try.
    private void FollowThrottle()
    {
        if (_ac == null || ThrottleForward is not double f) return;
        switch (_lever.Update(f, _ac.AtIdle))
        {
            case PowerCommand.Approach: _ac.ApproachPower(); _powerAdded = true; _announcer.Announce("Approach power."); break;
            case PowerCommand.Idle: _ac.Idle(); _announcer.Announce("Idle."); break;
        }
    }

    private void SayController()
    {
        if (_input is not { Connected: true }) { Asked("No game controller found: the arrow keys fly."); return; }
        if (!_flying) ReadStick();
        if (_stick is not { } s) { Asked($"{_input.Name} is not answering."); return; }
        string pitch = Math.Abs(s.PitchAft) <= StickMapping.DeadzoneFrac ? "pitch centred"
            : $"{StickMapping.Percent(s.PitchAft)} percent {(s.PitchAft > 0 ? "back" : "forward")}";
        string roll = Math.Abs(s.RollRight) <= StickMapping.DeadzoneFrac ? "roll centred"
            : $"{StickMapping.Percent(s.RollRight)} percent {(s.RollRight > 0 ? "right" : "left")}";
        string throttle = ThrottleForward is double f ? $", throttle {StickMapping.Percent(f)} percent forward" : "";
        string reversed = (_prefs.InvertStickPitch ? " Pitch reversed." : "") + (_prefs.ReverseThrottle ? " Throttle reversed." : "");
        Asked($"{_input.Name}: stick {pitch}, {roll}{throttle}.{reversed}");
    }

    // ---- Keys --------------------------------------------------------------------------------------------------

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
        if (msg.Msg != WM_KEYDOWN && msg.Msg != WM_SYSKEYDOWN) return base.ProcessCmdKey(ref msg, keyData);
        Keys key = keyData & Keys.KeyCode;
        // A held key's auto-repeat: the arrows' ramps ignore it themselves; every other key acts once per press
        // (a held Space would restart the try over and over). Bit 30 of lParam: the key was already down.
        bool repeat = (msg.LParam.ToInt64() & 0x40000000) != 0;
        if (repeat && key is not (Keys.Up or Keys.Down or Keys.Left or Keys.Right)) return true;
        bool shift = (keyData & Keys.Shift) != 0;
        if (shift && key == Keys.I)
        {
            _prefs.InvertStickPitch = !_prefs.InvertStickPitch;
            _prefs.Save();
            _pitchRate.Reset();
            Asked(_prefs.InvertStickPitch ? "Stick reversed: push to raise the nose." : "Stick normal: pull to raise the nose.");
            return true;
        }
        if (shift && key == Keys.T)
        {
            _prefs.ReverseThrottle = !_prefs.ReverseThrottle;
            _prefs.Save();
            _lever.Rebase(null);
            Asked(_prefs.ReverseThrottle ? "Throttle reversed." : "Throttle normal.");
            return true;
        }
        switch (key)
        {
            case Keys.Up: PressPitch(UpArrowRamp); return true;
            case Keys.Down: PressPitch(DownArrowRamp); return true;
            case Keys.Left: _bank -= _bankLeft.Press(); return true;
            case Keys.Right: _bank += _bankRight.Press(); return true;
            case Keys.Space: case Keys.Enter: StartTry(); return true;
            case Keys.T: TogglePower(); return true;
            case Keys.F: SayStatus(); return true;
            case Keys.P: SayAttitude(); return true;
            case Keys.R: Asked(_lastResult); return true;
            case Keys.C: SayController(); return true;
            case Keys.I:
                _invertPitchKeys = !_invertPitchKeys;
                _prefs.InvertArrows = _invertPitchKeys;
                _prefs.Save();
                ReleaseKeys();
                Asked(_invertPitchKeys ? "Down arrow raises the nose." : "Up arrow raises the nose.");
                return true;
            case Keys.F1: Asked(KeyList()); return true;
            case Keys.Escape: Close(); return true;
        }
        int pick = key is >= Keys.D1 and <= Keys.D9 ? key - Keys.D1 : key is >= Keys.NumPad1 and <= Keys.NumPad9 ? key - Keys.NumPad1 : -1;
        if (pick >= 0 && pick < _starts.Count)
        {
            _startIndex = pick;
            var s = _starts[pick];
            Asked($"{s.Name}: {s.About}. {StartState(s)} Space to start.");
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Up: UpArrowRamp.Release(); break;
            case Keys.Down: DownArrowRamp.Release(); break;
            case Keys.Left: _bankLeft.Release(); break;
            case Keys.Right: _bankRight.Release(); break;
        }
        base.OnKeyUp(e);
    }

    // The arrows' ramps: Up raises the nose unless I has swapped them.
    private KeyRamp UpArrowRamp => _invertPitchKeys ? _noseDown : _noseUp;
    private KeyRamp DownArrowRamp => _invertPitchKeys ? _noseUp : _noseDown;

    private void PressPitch(KeyRamp ramp)
    {
        double step = ramp.Press();
        _pitch += ramp == _noseUp ? step : -step;
    }

    private void ReleaseKeys()
    {
        _noseUp.Release(); _noseDown.Release(); _bankLeft.Release(); _bankRight.Release();
    }

    // The pilot's own key's answer: said at once, never held by the flare's cue window (CUE-3).
    private void Asked(string text)
    {
        using (_announcer.PilotAsked()) _announcer.AnnounceImmediate(text);
    }

    // ---- A try -------------------------------------------------------------------------------------------------

    private static string StartState(Start s) => StartStateOf(s);

    private static string StartStateOf(Start s)
    {
        var profile = ApproachRunner.ProfileFor(s.Scenario);
        var ac = ApproachRunner.StartAircraft(s.Scenario, profile);
        double wheelFt = ac.AglFt - profile.FlareAltitudeBiasFt;
        return $"{Tens(wheelFt)} feet, {ac.TasKt.ToString("0", Inv)} knots, {Tens(-ac.VsFpm)} feet a minute down.";
    }

    private void StartTry()
    {
        StopTry(announce: false);
        ReleaseKeys();
        string intro = PrepareTry();
        Asked(intro);
        // The clock starts once the start has been said, so visual guidance's first line does not cut it.
        _leadInS = SpokenLength.Seconds(intro) + 0.3;
        _clock.Restart();
        _flying = true;
        _timer.Start();
    }

    // A fresh try from the picked start: the model at the start state, the pilot's attitude on it, nothing measured.
    // Returns what the start is, to be said.
    private string PrepareTry()
    {
        _start = _starts[_startIndex];
        var sc = _start.Scenario;
        _start.EarPilot ??= EarPilotReference(sc);
        _profile = ApproachRunner.ProfileFor(sc);
        _ac = ApproachRunner.StartAircraft(sc, _profile);
        _pitch = _ac.PitchDeg;
        _bank = _ac.BankStdDeg;
        _t = 0;
        _flareAt = null;
        _measureFromS = 0;
        _pullAnnounced = _powerAdded = false;
        _flareStartWheelFt = double.NaN;
        _minWheelSinceFlare = double.PositiveInfinity;
        _maxBalloonFt = 0;
        _stats = new FlareFollowStats();
        _vg = null;
        _pitchRate.Reset(); _rollRate.Reset();
        _lever.Rebase(ThrottleForward);   // the lever where it rests now: only a move from here sets the power
        return $"{_start.Name}. {StartState(_start)}";
    }

    // Visual guidance as the app builds it: the tone from the pilot's saved settings, not headless; its flight
    // recording goes to the trainer's own log, and its flare window holds other lines as MainForm's does (CUE-1).
    private void StartGuidance()
    {
        var settings = SettingsManager.Current;
        _vg = new VisualGuidanceManager(_announcer)
        {
            HeadlessForHarness = _headless,
            FlightRecordForHarness = _headless ? static _ => { } : static line => WriteLog(FlightLog, line),
        };
        _vg.Toggle();
        var rwy = _start!.Scenario.Runway;
        _vg.Initialize(rwy.Runway, rwy.Airport,
            settings.VisualGuidanceToneWaveform, settings.VisualGuidanceToneVolume,
            settings.VisualGuidanceCurrentToneWaveform, settings.VisualGuidanceCurrentToneVolume,
            settings.VisualGuidanceHardPanTone, _profile!, settings.VisualGuidanceToneStyle);
    }

    private void StopTry(bool announce)
    {
        _timer.Stop();
        _flying = false;
        if (_vg is { IsActive: true }) _vg.Stop(announce);
        ReleaseKeys();
    }

    private void Tick()
    {
        if (!_flying || _ac == null || _start == null || _profile == null) return;
        double now = _clock.Elapsed.TotalSeconds;
        if (_vg == null)
        {
            if (now < _leadInS) return;
            _clock.Restart();
            now = 0;
            // Visual guidance's clock (VP-1's SimClock) is the try's own time, which runs with the real clock.
            SimClock.Override = StartClock();
            StartGuidance();
        }
        double dt = 1.0 / Fps;
        // The controller once a tick (100 times a second); the frames caught up below fly that reading.
        ReadStick();
        FollowThrottle();
        // Real time: catch up in fixed frames, never more than half a second at once (a stall is skipped, not raced).
        if (now - _t > 0.5) _t = now - 0.5;
        while (_flying && _t + dt <= now) Frame(dt);
    }

    private Func<DateTime> StartClock()
    {
        var zero = DateTime.UtcNow;
        return () => zero.AddSeconds(_t);
    }

    // One frame, in the harness's order (ApproachRunner.RunOne): feed visual guidance, the pilot's input, the model.
    private void Frame(double dt)
    {
        var ac = _ac!; var vg = _vg!; var profile = _profile!; var sc = _start!.Scenario;
        VgFeed.Feed(vg, ac.ToSimFrame());
        double wheelFt = ac.AglFt - profile.FlareAltitudeBiasFt;

        if (_flareAt == null && vg.PhaseForHarness == "Flare")
        {
            _flareAt = _t;
            _flareStartWheelFt = wheelFt;
            ac.Idle();   // the autothrottle to idle at the flare, as the harness flies it
        }
        if (_flareAt != null)
        {
            _minWheelSinceFlare = Math.Min(_minWheelSinceFlare, wheelFt);
            _maxBalloonFt = Math.Max(_maxBalloonFt, wheelFt - _minWheelSinceFlare);
        }

        // The balloon start: from the flare the nose goes to the scenario's pull at the pilot's pitch rate, then back to the pilot.
        bool pulling = sc.FlarePullDeg is double && _flareAt is double fa && _t < fa + sc.FlarePullS;
        double maxStep = ApproachAircraftSpecs.For(sc.Kind).PitchRateDegS * dt;
        // The stick's rates follow it all along (a pull held through a balloon's takeover acts at the hand-back).
        double stickPitchRate = _pitchRate.Step(StickPitch, dt), stickRollRate = _rollRate.Step(StickRoll, dt);
        if (pulling)
        {
            _pitch += Math.Clamp(sc.FlarePullDeg!.Value - _pitch, -maxStep, maxStep);
            ReleaseKeys();
        }
        else
        {
            if (sc.FlarePullDeg is double && _flareAt != null && !_pullAnnounced)
            {
                _pullAnnounced = true;
                _measureFromS = _t + FlareFollowStats.HandBackGraceS(ac.PitchDeg - vg.DesiredPitchForHarness, maxStep / dt);
                _announcer.Announce("Your controls.");
            }
            _pitch += _noseUp.Advance(dt) - _noseDown.Advance(dt) + stickPitchRate * dt;
            _bank += _bankRight.Advance(dt) - _bankLeft.Advance(dt) + stickRollRate * dt;
        }
        _pitch = Math.Clamp(_pitch, MinPitchDeg, MaxPitchDeg);
        _bank = Math.Clamp(_bank, -MaxBankDeg, MaxBankDeg);

        _stats.Add(wheelFt, ac.PitchDeg, vg.DesiredPitchForHarness, pilotHasControls: !pulling && _t >= _measureFromS);
        ac.Step(dt, _bank, _pitch);
        _t += dt;

        var (along, cross) = ApproachRunways.Locate(sc.Runway, ac.Lat, ac.Lon);
        if (ac.VsFpm <= 0 && ac.AglFt - profile.FlareAltitudeBiasFt <= 0) { Landed(along, cross); return; }
        if (_t > MaxTryS) Ended("No touchdown in two minutes. Space for another try.");
        else if (along < ApproachRunways.FarEndNm(sc.Runway)) Ended("Past the runway's end in the air. Space for another try.");
    }

    private void Ended(string text)
    {
        StopTry(announce: false);
        _lastResult = text;
        _announcer.AnnounceImmediate(text);
        AppendText(text);
        if (!_headless) WriteLog(TryLog, $"TRY|{_start!.HarnessScenario}|noTouchdown|{text}");
    }

    private void Landed(double alongNm, double crossNm)
    {
        var ac = _ac!; var sc = _start!.Scenario;
        double touchdownFpm = -ac.VsFpm, touchdownKt = ac.TasKt;
        StopTry(announce: false);
        var place = ApproachRunner.LandingEndReason(sc.Runway, alongNm, crossNm) switch
        {
            "landedShort" => TouchdownPlace.BeforeThreshold,
            "landedLong" => TouchdownPlace.PastRunwayEnd,
            "offRunway" => TouchdownPlace.BesideRunway,
            _ => TouchdownPlace.Runway,
        };
        var ear = _start.EarPilot ?? (double.NaN, 0);
        var tuning = VisualGuidanceVerticalTuning.Default;
        var t = new FlareTry(touchdownFpm, -alongNm * 6076.12, place, _stats.AverageDeg, _stats.WorstDeg, _stats.MeanSignedDeg,
            _stats.Frames, ear.Fpm, ear.WorstDeg, tuning.FlareNoseCallDeg);
        _lastResult = FlareVerdict.Compose(t);
        _announcer.AnnounceImmediate(_lastResult);
        AppendText($"{_start.Name}: {_lastResult}");
        if (!_headless) WriteLog(TryLog, FlareVerdict.LogLine(_start.HarnessScenario, t, _flareStartWheelFt, touchdownKt, _maxBalloonFt, _powerAdded));
    }

    private void TogglePower()
    {
        if (!_flying || _ac == null) { Asked("Power works during a try."); return; }
        if (_ac.AtIdle) { _ac.ApproachPower(); _powerAdded = true; Asked("Approach power."); }
        else { _ac.Idle(); Asked("Idle."); }
    }

    private void SayStatus()
    {
        if (_vg is not { IsActive: true }) { Asked("Visual guidance is off. Space starts a try."); return; }
        _vg.NotifyManualQuery();
        Asked(_vg.GetStatusReadout());
    }

    private void SayAttitude()
    {
        if (_ac == null || _profile == null) { Asked("No try flown yet."); return; }
        double wheelFt = _ac.AglFt - _profile.FlareAltitudeBiasFt;
        string pitch = _ac.PitchDeg >= 0 ? $"{_ac.PitchDeg.ToString("0.0", Inv)} up" : $"{(-_ac.PitchDeg).ToString("0.0", Inv)} down";
        _vg?.NotifyManualQuery();
        Asked($"Pitch {pitch}, {wheelFt.ToString("0", Inv)} feet, {_ac.TasKt.ToString("0", Inv)} knots.");
    }

    // ---- The ear pilot's reference ------------------------------------------------------------------------------

    // The harness's ear pilot (TonePilot, hearing only what the one tone conveys) flying the same start, headless:
    // its sink at touchdown, and its own worst pitch difference from the cue over the last 50 ft (left out while a
    // balloon scenario's pull flies the nose).
    private static (double Fpm, double WorstDeg) EarPilotReference(ApproachScenario sc)
    {
        var stats = new FlareFollowStats();
        var profile = ApproachRunner.ProfileFor(sc);
        double? flareAt = null, measureFrom = null;
        double rate = ApproachAircraftSpecs.For(sc.Kind).PitchRateDegS;
        var redirect = Log.Redirect;
        Log.Redirect = (_, _) => { };   // a simulated approach writes nothing to the pilot's logs
        try
        {
            var m = ApproachRunner.RunOne(sc, trace: null, afterFeed: (t, fed, vg) =>
            {
                if (flareAt == null && vg.PhaseForHarness == "Flare") flareAt = t;
                bool pulling = sc.FlarePullDeg is double && flareAt is double fa && t < fa + sc.FlarePullS;
                double pitch = VisualGuidanceManager.PitchDegreesFromSimConnect(fed.PitchRad);
                if (sc.FlarePullDeg is double && flareAt != null && !pulling)
                    measureFrom ??= t + FlareFollowStats.HandBackGraceS(pitch - vg.DesiredPitchForHarness, rate);
                stats.Add(fed.AglFt - profile.FlareAltitudeBiasFt, pitch, vg.DesiredPitchForHarness, !pulling && t >= (measureFrom ?? 0));
            });
            return (m.TouchdownVsFpm ?? double.NaN, stats.WorstDeg);
        }
        finally { Log.Redirect = redirect; }
    }

    // ---- Output ------------------------------------------------------------------------------------------------

    private void AppendText(string line)
    {
        _text.AppendText(line + Environment.NewLine + Environment.NewLine);
    }

    // The trainer's logs go through the app's own channels into its logs folder (CORE-14, CORE-15). Everything else
    // the app would log while the trainer runs (visual guidance's debug lines) is dropped, so the pilot's debug.log
    // gets no trainer lines: Log.Redirect is lifted only for the trainer's own line.
    private static void WriteLog(LogChannel channel, string line)
    {
        var redirect = Log.Redirect;
        Log.Redirect = null;
        try { channel.Info(line); }
        finally { Log.Redirect = redirect; }
    }

    private static string Tens(double v) => (Math.Round(v / 10.0) * 10).ToString("#,0", Inv);

    // ---- Entry -------------------------------------------------------------------------------------------------

    /// <summary>
    /// Runs the trainer on its own STA thread until Escape. Reads the pilot's saved settings without ever writing them:
    /// the settings file is parsed here and handed to <see cref="SettingsManager"/> in place of its own load, which
    /// may save a migration.
    /// </summary>
    public static int Run()
    {
        int code = 0;
        var thread = new Thread(() =>
        {
            try
            {
                UseSettingsReadOnly();
                Log.Init();
                Log.Redirect = (_, _) => { };
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // An exception in the window's own events is logged and said, and the trainer flies on: WinForms'
                // own dialog for it is easy to close by a key meant for the trainer, which quits it with no trace.
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                using var announcer = new ScreenReaderAnnouncer(IntPtr.Zero);
                Application.ThreadException += (_, e) =>
                {
                    WriteLog(TryLog, $"ERROR|{e.Exception}");
                    announcer.AnnounceImmediate("Trainer error, logged. Space for another try.");
                };
                Application.Run(new FlareTrainer(announcer));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"flare trainer: {ex}");
                try { WriteLog(TryLog, $"ERROR|{ex}"); } catch (Exception) { }
                code = 1;
            }
            finally
            {
                Log.Redirect = null;
                Log.Shutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return code;
    }

    /// <summary>
    /// `flare --selftest`: each start's state and the ear pilot's landing from it, headless (no window, no sound, no
    /// logs), so a change to the model or the guidance shows what the trainer's reference became.
    /// </summary>
    public static int Check()
    {
        var redirect = Log.Redirect;
        Log.Redirect = (_, _) => { };
        try
        {
            int failed = 0;
            // What the live trainer would speak and sound with, found without saying or playing anything.
            UseSettingsReadOnly();
            var settings = SettingsManager.Current;
            string? reader = ScreenReaderOutput.Shared.DetectNow();
            Console.WriteLine($"Speech: {settings.AnnouncementMode} mode, screen reader {reader ?? "none found"}. Tone: {settings.VisualGuidanceToneStyle}, " +
                $"volume {settings.VisualGuidanceToneVolume.ToString("0.00", Inv)}.");
            var starts = BuildStarts();
            for (int i = 0; i < starts.Count; i++)
            {
                var s = starts[i];
                var (fpm, worst) = EarPilotReference(s.Scenario);
                Console.WriteLine($"{s.Name} ({s.HarnessScenario}): {StartStateOf(s)} Ear pilot: {fpm.ToString("0", Inv)} fpm, worst {worst.ToString("0.00", Inv)}° off the cue below 50 ft.");
                if (double.IsNaN(fpm)) failed++;
                // The trainer's own loop, flown by a pilot who holds the cue exactly (at the C680's pitch rate) and
                // one who never moves the controls: each must end, and say a result.
                foreach (bool follow in new[] { true, false })
                {
                    var speech = new ApproachSpeech(() => 0);
                    using var trainer = new FlareTrainer(speech, headless: true) { _startIndex = i };
                    string result = trainer.FlyHeadless(follow);
                    Console.WriteLine($"  {(follow ? "on the cue" : "hands off ")}: {result}");
                    if (!result.StartsWith("Touchdown", StringComparison.Ordinal) && follow) failed++;
                }
            }
            return failed == 0 ? 0 : 1;
        }
        finally { Log.Redirect = redirect; }
    }

    // Check's flight: the trainer's frames in simulated time, the pitch on the cue (follow) or left alone.
    private string FlyHeadless(bool follow)
    {
        PrepareTry();
        _flying = true;
        SimClock.Override = StartClock();
        StartGuidance();
        double dt = 1.0 / Fps, rate = ApproachAircraftSpecs.For(_start!.Scenario.Kind).PitchRateDegS;
        while (_flying)
        {
            var sc = _start.Scenario;
            bool pulling = sc.FlarePullDeg is double && _flareAt is double fa && _t < fa + sc.FlarePullS;
            if (follow && !pulling && _vg!.PhaseForHarness != "NotStarted")
                _pitch += Math.Clamp(_vg.DesiredPitchForHarness - _pitch, -rate * dt, rate * dt);
            Frame(dt);
        }
        return _lastResult;
    }

    private static void UseSettingsReadOnly()
    {
        string file = SettingsManager.GetSettingsFilePath();
        UserSettings settings;
        try
        {
            settings = File.Exists(file)
                ? JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(file), SettingsManager.JsonOptions) ?? new UserSettings()
                : new UserSettings();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"settings not read ({ex.Message}); the defaults are used");
            settings = new UserSettings();
        }
        typeof(SettingsManager).GetField("_currentSettings", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(null, settings);
    }
}

/// <summary>
/// The trainer's own choices, kept between runs in <c>flare_trainer.json</c> beside the app's settings file (which the
/// trainer never writes): the arrows swapped (I), the stick's pitch reversed (Shift I), the throttle reversed (Shift T).
/// </summary>
sealed class FlareTrainerPrefs
{
    public bool InvertArrows { get; set; }
    public bool InvertStickPitch { get; set; }
    public bool ReverseThrottle { get; set; }

    private static string FilePath => Path.Combine(Path.GetDirectoryName(SettingsManager.GetSettingsFilePath())!, "flare_trainer.json");

    public static FlareTrainerPrefs Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<FlareTrainerPrefs>(File.ReadAllText(FilePath)) ?? new() : new();
        }
        catch (Exception) { return new(); }   // unreadable: the defaults, rewritten at the next change
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { }   // not kept this time; the choice still holds for this run
    }
}
