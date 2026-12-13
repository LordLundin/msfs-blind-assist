using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The GMC buttons in the Ctrl+P window and in the Ctrl+A / H / S / V target windows (<see cref="C680ModeButtons"/>).
/// A press goes through the definition's own write router, so every window and the panel write alike ([C680-1]).
/// <para>
/// One confirmation per press (CORE-7, [C680-26]). A press of the FOCUSED button (Space, Enter, a click) is read back
/// by the screen reader, which reads the button's new name ("FLC: On"): its row is marked in MainForm's echo window and
/// the FMA is told (<see cref="NoteFmaPress"/>), so the FMA line leaves out that mode. A press by its Alt letter from
/// elsewhere in the window leaves the focus where it was, so the reader says nothing: then the row is not marked and
/// the FMA is not told, and the FMA line (or, with it muted or unread, the row) is the one confirmation.
/// </para>
/// </summary>
public partial class SkywardC680Definition
{
    // Set while a press the screen reader did not read is routed: its mode is the FMA line's to say in full.
    private bool _pressUnreadByReader;

    // The approach's vertical mode last seen armed while APR is on (C680ModeButtons.ApproachVertical).
    private string _approachVertical = "";

    /// <summary>
    /// A button's state: a mode button with its row on in the FMA's words while the FMA is read ("LOC, GS armed",
    /// <see cref="C680ModeButtons.StateFromFma"/>), else in its row's own words ("On", "Engaged", "Armed"); "--" before
    /// it is read, "" for none.
    /// </summary>
    internal string AutopilotButtonState(SimConnectManager sc, C680ModeButton button)
    {
        if (button.StateRow is not { } key) return "";
        var v = sc.GetCachedVariableValue(key);
        if (v == null) return "--";
        if (_fmaMonitor?.Reading is { } fma && v.Value > 0.5)
        {
            bool approachOn = sc.GetCachedVariableValue(C680ModeButtons.ApproachKey) > 0.5;
            _approachVertical = C680ModeButtons.ApproachVertical(_approachVertical, fma, approachOn);
            string modes = C680ModeButtons.StateFromFma(key, fma, approachOn, _approachVertical);
            if (modes.Length > 0) return modes;
        }
        if (GetVariables().TryGetValue(key, out var d) && d.ValueDescriptions is { } words
            && words.TryGetValue(Math.Round(v.Value), out var word)) return word;
        return v.Value > 0.5 ? "On" : "Off";
    }

    /// <summary>
    /// Presses a GMC button: a toggle writes the opposite of its row's state, any other press 1. With
    /// <paramref name="readerSaysIt"/> (the focused button) the press is marked for MainForm's echo window through
    /// <paramref name="markUiEcho"/> and told to the FMA; without it neither, so the FMA or the row speaks the result.
    /// </summary>
    internal C680FocusedPress? PressAutopilotButton(C680ModeButton button, bool readerSaysIt, SimConnectManager sc, ScreenReaderAnnouncer ann,
        Action<string, double>? markUiEcho)
    {
        double value = 1;
        if (button.Toggle) value = (sc.GetCachedVariableValue(button.Key) ?? 0) > 0.5 ? 0 : 1;
        (string row, double expected)? marked = null;
        if (readerSaysIt)
        {
            if (button.Toggle) marked = (button.Key, value);
            else if (button.StateKey == "C680_AT_STATUS")   // the AT button arms from Off or Disconnected, else disconnects
                marked = (button.StateKey, (sc.GetCachedVariableValue(button.StateKey) ?? 0) >= 2 ? 1 : 2);
            else if (button.StateKey == SpeedUnitsRowKey)   // Speed Units flips its row: the reader reads the new name
                marked = (button.StateKey, (sc.GetCachedVariableValue(button.StateKey) ?? 0) > 0.5 ? 0 : 1);
            if (marked is { } m) markUiEcho?.Invoke(m.row, m.expected);
        }
        if (!GetVariables().TryGetValue(button.Key, out var def)) return null;
        _pressUnreadByReader = !readerSaysIt;
        try { HandleUIVariableSet(button.Key, value, def, sc, ann); }
        finally { _pressUnreadByReader = false; }
        // Taken after the mark, so this press's window never ends before MainForm's echo window does.
        string? fmaLabel = readerSaysIt && FmaModeRows.Contains(button.Key) ? FmaEchoLabel(def) : null;
        return marked is null && fmaLabel is null ? null
            : new C680FocusedPress(marked?.row, marked?.expected ?? 0, fmaLabel, Environment.TickCount64);
    }

    /// <summary>
    /// The Ctrl+P window closed before it showed these focused presses' new state, so the screen reader never read
    /// them (C680-BUGS, AP pressed and the window closed at once, 2026-12-11). Each is still confirmed once
    /// (CORE-7): an FMA mode the FMA speaks is said by the FMA line in full again; a row MainForm's echo window holds
    /// back (AP, YD, AT, a muted FMA's mode row) is said here when it lands, in the row's own words, until that
    /// window ends and the row speaks for itself. Presses whose window has already ended are left alone.
    /// </summary>
    internal void ConfirmUnreadPresses(IReadOnlyList<C680FocusedPress> presses, SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        long now = Environment.TickCount64;
        foreach (var press in presses)
        {
            if (now - press.AtMs >= C680FmaAnnouncer.PressEchoMs) continue;
            // A mode the FMA speaks (or a mode row no echo holds back): the FMA line says it in full.
            if (press.FmaLabel is { } label && (press.Row is not { } modeRow || FmaSpeaksFor(modeRow)))
            {
                _fmaMonitor?.ForgetPress(label);
                continue;
            }
            if (press.Row is { } row && GetVariables().TryGetValue(row, out var rowDef)) AwaitUnreadPress(press, rowDef, sc, ann);
        }
    }

    private void AwaitUnreadPress(C680FocusedPress press, SimVarDefinition rowDef, SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        switch (C680FocusedPress.Step(press, sc.GetCachedVariableValue(press.Row!), Environment.TickCount64))
        {
            case C680UnreadPressStep.Speak:
                ann.Announce(C680FocusedPress.Line(rowDef, press.Expected));
                break;
            case C680UnreadPressStep.Wait:
                After(C680FocusedPress.PollMs, () => AwaitUnreadPress(press, rowDef, sc, ann));
                break;
        }
    }

    /// <summary>Whether the window's focused control is this button: the screen reader then reads its new name.</summary>
    private static bool IsFocusedButton(C680ModeButton button)
        => Form.ActiveForm?.ActiveControl is Button b
           && (b.Text == button.Text || b.Text.StartsWith(button.Text + ":", StringComparison.Ordinal));

    /// <summary>
    /// Ctrl+A, Ctrl+H, Ctrl+S and Ctrl+V: the typed target and the GMC mode buttons that go with it, as the DA40 and
    /// the Boeings lay them out. The window stays open: Enter sets the value and says it once; an Alt letter first sets
    /// a typed value not yet set (so "type, Alt+L" sets the altitude, then FLC), then presses its button, except Speed
    /// Units, which is pressed as it is (the typed value stays in the box for Enter). Escape closes.
    /// </summary>
    private void ShowTargetWindow(HotkeyAction action, string title, string what, string range,
        Func<string, (bool isValid, string message)> validator, Func<double, string> apply,
        SimConnectManager sc, ScreenReaderAnnouncer ann, Form parent, HotkeyManager hk)
    {
        if (!sc.IsConnected) { ann.AnnounceImmediate("Not connected to simulator."); return; }
        hk.ExitInputHotkeyMode();   // the mode's own Alt keys (Alt+P, Alt+M) would take the window's letters
        Action<string, double> markUiEcho = (key, expected) => (parent as MainForm)?.SuppressUiEcho(key, expected);
        string id = "target:" + action;
        if (_windows.TryGetValue(id, out var open) && !open.IsDisposed) open.Close();   // a fresh box each time
        ShowWindow(id, () =>
        {
            var toggles = C680ModeButtons.ForTargetWindow(action).Select(b => new ToggleButtonDef(
                b.Text, () => AutopilotButtonState(sc, b), () => PressAutopilotButton(b, IsFocusedButton(b), sc, ann, markUiEcho))
            {
                // The reader, the FMA or the row confirms the press; the window's own read-back would be a second one.
                SuppressStateAnnounce = () => true,
                // Speed Units changes what the box accepts: it is pressed as it is, never through the typed value, or a
                // value refused for its units ("... or change Speed Units first") would block the very press (2026-12-10).
                AppliesTypedValueFirst = b.Key != SpeedUnitsKey
            }).ToList();
            return new ValueInputForm(title, what, range, ann, validator, toggles, input =>
            {
                if (Utils.NumberParsing.TryParseTyped(input, out double v)) ann.AnnounceImmediate(TargetSetLine(what, apply(v)));
            })
            {
                ShowCancelButton = false,
                ApplyTypedValueBeforeButtons = true
            };
        });
    }

    internal const string AltitudeWhat = "Altitude", HeadingWhat = "Heading";

    /// <summary>"15000 feet": the altitude preselect as the set rounds it (to 100). Invariant culture. Pure.</summary>
    internal static string AltitudeTargetWords(double v) => FormattableString.Invariant($"{RoundedAltitude(v):0} feet");

    private static double RoundedAltitude(double v) => Math.Round(v / 100) * 100 + 0.0;

    /// <summary>The heading bug as the set takes it, 0 to 359.</summary>
    private static int RoundedHeading(double v) => ((int)Math.Round(v) % 360 + 360) % 360;

    /// <summary>"90 degrees", north as 360. Invariant culture. Pure.</summary>
    internal static string HeadingTargetWords(double v)
    {
        int h = RoundedHeading(v);
        return FormattableString.Invariant($"{(h == 0 ? 360 : h)} degrees");
    }

    /// <summary>Sets the altitude preselect and marks its row said, so its settle does not say it again. Returns the words.</summary>
    private string ApplyAltitudeTarget(double v, SimConnectManager sc)
    {
        RunCommands("C680_AP_ALT_SET", RoundedAltitude(v), sc);
        MarkSpokenByUs("C680_AP_ALT_SEL");
        return AltitudeTargetWords(v);
    }

    /// <summary>Sets the heading bug and marks its row said. Returns the words.</summary>
    private string ApplyHeadingTarget(double v, SimConnectManager sc)
    {
        RunCommands("C680_AP_HDG_SET", RoundedHeading(v), sc);
        MarkSpokenByUs("C680_AP_HDG_BUG");
        return HeadingTargetWords(v);
    }
}
