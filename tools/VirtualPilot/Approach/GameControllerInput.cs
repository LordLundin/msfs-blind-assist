using System.Diagnostics;
using System.Globalization;
using Vortice.DirectInput;

namespace VirtualPilot.Approach;

/// <summary>One reading of the controller, each axis −1 to 1 before the deadzone: aft and right positive; the throttle's raw position, null without one.</summary>
readonly record struct StickReading(double PitchAft, double RollRight, double? Throttle);

/// <summary>
/// The flare trainer's game controller (docs/virtual-pilot.md, "Flare trainer"), through DirectInput, which every
/// yoke, stick and HOTAS speaks: the first flight controller or joystick attached (a gamepad if there is nothing
/// else; wheels and pedals are passed over), its X and Y axes as roll and pitch, and its first slider, else its Z
/// axis, as the throttle (none on a gamepad, whose Z is its triggers). Read without the window's focus
/// (non-exclusive, background), so the trainer keeps flying whichever window the screen reader is in.
/// </summary>
sealed class GameControllerInput : IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private sealed record Axis(string Label, Func<JoystickState, int> Read, int Min, int Max)
    {
        public double Normalized(JoystickState s) => StickMapping.Normalize(Read(s), Min, Max);
    }

    private readonly IDirectInput8 _di;
    private readonly IntPtr _hwnd;
    private IDirectInputDevice8? _dev;
    private Guid _guid;
    private Axis? _roll, _pitch, _throttle;

    public string? Name { get; private set; }
    public bool Connected => _dev != null;
    public bool HasThrottle => _throttle != null;

    public GameControllerInput(IntPtr hwnd)
    {
        _di = DInput.DirectInput8Create();
        _hwnd = hwnd;
    }

    /// <summary>Which kinds the trainer flies with, best first; -1 for those it passes over.</summary>
    private static int Rank(DeviceType t) => t switch
    {
        DeviceType.Flight => 0,
        DeviceType.Joystick => 1,
        DeviceType.Gamepad => 2,
        _ => -1,   // wheels, pedals (supplemental), first-person and other controls
    };

    private static List<DeviceInstance> Attached(IDirectInput8 di)
        => di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly).ToList();

    /// <summary>With none open, opens the best controller attached; true when one was opened now.</summary>
    public bool TryConnect()
    {
        if (_dev != null) return false;
        foreach (var d in Attached(_di).Where(d => Rank(d.Type) >= 0).OrderBy(d => Rank(d.Type)))
        {
            if (Open(_di, d, _hwnd) is not { } opened) continue;
            (_dev, _roll, _pitch, _throttle) = opened;
            _guid = d.InstanceGuid;
            Name = string.IsNullOrWhiteSpace(d.ProductName) ? d.InstanceName.Trim() : d.ProductName.Trim();
            return true;
        }
        return false;
    }

    // The device acquired with its roll, pitch and throttle axes, or null without an X and a Y axis (or when it refuses).
    private static (IDirectInputDevice8 Dev, Axis Roll, Axis Pitch, Axis? Throttle)? Open(IDirectInput8 di, DeviceInstance d, IntPtr hwnd)
    {
        IDirectInputDevice8? dev = null;
        try
        {
            dev = di.CreateDevice(d.InstanceGuid);
            dev.SetDataFormat<RawJoystickState>();
            dev.SetCooperativeLevel(hwnd, CooperativeLevel.NonExclusive | CooperativeLevel.Background);
            var axes = Axes(dev);
            Axis? roll = axes.FirstOrDefault(a => a.Label == "X"), pitch = axes.FirstOrDefault(a => a.Label == "Y");
            if (roll == null || pitch == null) { dev.Dispose(); return null; }
            Axis? throttle = d.Type == DeviceType.Gamepad ? null
                : axes.FirstOrDefault(a => a.Label == "Slider 1") ?? axes.FirstOrDefault(a => a.Label == "Z");
            if (dev.Acquire().Failure) { dev.Dispose(); return null; }
            return (dev, roll, pitch, throttle);
        }
        catch (Exception)
        {
            dev?.Dispose();
            return null;
        }
    }

    // Every absolute axis the device reports, by the DirectInput axis it maps to, with its own range.
    private static List<Axis> Axes(IDirectInputDevice8 dev)
    {
        var list = new List<Axis>();
        int slider = 0;
        foreach (var o in dev.GetObjects(DeviceObjectTypeFlags.AbsoluteAxis))
        {
            var range = dev.GetObjectPropertiesById(o.ObjectId).Range;
            Axis? a = null;
            Guid t = o.ObjectType;
            if (t == ObjectGuid.XAxis) a = new("X", s => s.X, range.Minimum, range.Maximum);
            else if (t == ObjectGuid.YAxis) a = new("Y", s => s.Y, range.Minimum, range.Maximum);
            else if (t == ObjectGuid.ZAxis) a = new("Z", s => s.Z, range.Minimum, range.Maximum);
            else if (t == ObjectGuid.RxAxis) a = new("X rotation", s => s.RotationX, range.Minimum, range.Maximum);
            else if (t == ObjectGuid.RyAxis) a = new("Y rotation", s => s.RotationY, range.Minimum, range.Maximum);
            else if (t == ObjectGuid.RzAxis) a = new("Z rotation", s => s.RotationZ, range.Minimum, range.Maximum);
            else if (t == ObjectGuid.Slider && slider < 2)
            {
                int i = slider++;
                a = new($"Slider {i + 1}", s => s.Sliders[i], range.Minimum, range.Maximum);
            }
            if (a != null && list.All(x => x.Label != a.Label)) list.Add(a);
        }
        return list;
    }

    /// <summary>
    /// The controller's axes now, or null with none open. A controller that stops answering (unplugged) is closed:
    /// <paramref name="lost"/> is then true, once.
    /// </summary>
    public StickReading? Read(out bool lost)
    {
        lost = false;
        if (_dev == null) return null;
        try
        {
            if (_dev.Poll().Failure && (_dev.Acquire().Failure || _dev.Poll().Failure))
            {
                if (!_di.IsDeviceAttached(_guid)) { Close(); lost = true; }
                return null;
            }
            var s = _dev.GetCurrentJoystickState();
            return new StickReading(_pitch!.Normalized(s), _roll!.Normalized(s), _throttle?.Normalized(s));
        }
        catch (Exception)
        {
            Close();
            lost = true;
            return null;
        }
    }

    private void Close()
    {
        try { _dev?.Unacquire(); } catch (Exception) { }
        _dev?.Dispose();
        _dev = null;
        _roll = _pitch = _throttle = null;
    }

    public void Dispose()
    {
        Close();
        _di.Dispose();
    }

    /// <summary>
    /// `flare --joystick`: every game controller attached, which one the trainer would fly with, each axis's range,
    /// and what each axis read over three seconds (its lowest, highest and last). Console only: no window, no sound.
    /// </summary>
    public static int Probe()
    {
        using var di = DInput.DirectInput8Create();
        var all = Attached(di);
        if (all.Count == 0) { Console.WriteLine("No game controller attached."); return 1; }
        var pick = all.Where(d => Rank(d.Type) >= 0).OrderBy(d => Rank(d.Type)).FirstOrDefault();
        foreach (var d in all)
        {
            string role = Rank(d.Type) < 0 ? "passed over" : d.InstanceGuid == pick?.InstanceGuid ? "the trainer's controller" : "not first";
            Console.WriteLine($"{d.ProductName.Trim()} ({d.Type}, {role})");
            using var dev = di.CreateDevice(d.InstanceGuid);
            dev.SetDataFormat<RawJoystickState>();
            dev.SetCooperativeLevel(IntPtr.Zero, CooperativeLevel.NonExclusive | CooperativeLevel.Background);
            var axes = Axes(dev);
            if (dev.Acquire().Failure) { Console.WriteLine("  could not be read"); continue; }
            var lo = axes.Select(_ => int.MaxValue).ToArray();
            var hi = axes.Select(_ => int.MinValue).ToArray();
            var last = new int[axes.Count];
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 3)
            {
                dev.Poll();
                var s = dev.GetCurrentJoystickState();
                for (int i = 0; i < axes.Count; i++)
                {
                    last[i] = axes[i].Read(s);
                    lo[i] = Math.Min(lo[i], last[i]);
                    hi[i] = Math.Max(hi[i], last[i]);
                }
                Thread.Sleep(20);
            }
            dev.Unacquire();
            bool gamepad = d.Type == DeviceType.Gamepad;
            string? throttle = gamepad ? null : axes.Any(a => a.Label == "Slider 1") ? "Slider 1" : axes.Any(a => a.Label == "Z") ? "Z" : null;
            for (int i = 0; i < axes.Count; i++)
            {
                var a = axes[i];
                string use = a.Label == "X" ? " (roll)" : a.Label == "Y" ? " (pitch)" : a.Label == throttle ? " (throttle)" : "";
                Console.WriteLine($"  {a.Label}{use}: range {a.Min.ToString(Inv)} to {a.Max.ToString(Inv)}, read {lo[i].ToString(Inv)} to {hi[i].ToString(Inv)}, " +
                    $"last {last[i].ToString(Inv)} ({(Math.Round(StickMapping.Normalize(last[i], a.Min, a.Max), 3) + 0.0).ToString("+0.000;-0.000;0.000", Inv)})");
            }
            var x = axes.FirstOrDefault(a => a.Label == "X");
            var y = axes.FirstOrDefault(a => a.Label == "Y");
            if (x != null && y != null)
            {
                int xi = axes.IndexOf(x), yi = axes.IndexOf(y);
                string? note = StickMapping.OffCentreNote(StickMapping.Normalize(last[yi], y.Min, y.Max), StickMapping.Normalize(last[xi], x.Min, x.Max));
                Console.WriteLine($"  centre check: {note ?? "the stick rests at its centre"}");
            }
        }
        return 0;
    }
}
