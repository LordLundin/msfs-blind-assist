using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Forms.Citation680;

/// <summary>
/// The GMC 7200 as a grid of buttons (the Ctrl+P panel), under a read-only FMA box that shows the
/// PFD's flight mode annunciator as text. Every button shows its live state from the SimConnect
/// cache, in the words of the variable it reads (the same row the panel shows), and routes its
/// press through the definition's own write router, so the window and the panel can never disagree
/// on a transport. No announcement on press: the screen reader speaks the button, and the label
/// refreshes so the new state reads on focus.
/// </summary>
public class C680AutopilotWindow : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly SkywardC680Definition _def;
    private readonly SimConnectManager _sc;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly IntPtr _previousWindow;
    private readonly List<(Button button, string label, string key, bool toggle, string? stateKey)> _buttons = new();
    private readonly TextBox _fma;
    private readonly System.Windows.Forms.Timer _refresh = new() { Interval = 500 };

    private readonly Action<string, double>? _markUiEcho;

    public C680AutopilotWindow(SkywardC680Definition def, SimConnectManager sc, ScreenReaderAnnouncer announcer,
        Action<string, double>? markUiEcho = null)
    {
        _def = def; _sc = sc; _announcer = announcer; _markUiEcho = markUiEcho;
        _previousWindow = GetForegroundWindow();
        Text = "Citation Sovereign+ Autopilot";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = true; KeyPreview = true;
        StartPosition = FormStartPosition.CenterScreen;

        // label, the key a press goes to, whether it toggles that key, and the key its state is read
        // from when the press key has none of its own (VNAV, AT).
        var rows = new (string label, string key, bool toggle, string? stateKey)[]
        {
            ("AP", "C680_AP_MASTER", true, null), ("YD", "C680_AP_YD", true, null),
            ("FD Left", "C680_AP_FD_L", true, null), ("FD Right", "C680_AP_FD_R", true, null),
            ("HDG", "C680_AP_HDG", true, null), ("NAV", "C680_AP_NAV", true, null),
            ("APR", "C680_AP_APR", true, null), ("BC", "C680_AP_BC", true, null),
            ("ALT", "C680_AP_ALT", true, null), ("VS", "C680_AP_VS", true, null),
            ("FLC", "C680_AP_FLC", true, null), ("VNAV", "C680_AP_VNAV", false, "C680_AP_VNAV_STATE"),
            ("TO/GA", "C680_TOGA", false, null), ("AT", "C680_AT_ARM", false, "C680_AT_STATUS"),
            ("AT Disconnect", "C680_AT_DISC", false, null), ("AP Disconnect", "C680_AP_DISC", false, null),
            ("Speed Source", "C680_AP_SPD_MANUAL", true, null),
        };
        const int col1 = 15, col2 = 215, w = 190, h = 38, rowH = 48;
        int y = 15, tab = 0;
        // VAT-13: status text is a read-only TextBox, in the tab order, never a Label.
        _fma = new TextBox
        {
            ReadOnly = true, Multiline = true, AccessibleName = "Flight mode annunciator", Location = new Point(col1, y),
            Size = new Size(col2 + w - col1, 3 * h), TabIndex = tab++, Text = FmaText()
        };
        Controls.Add(_fma);
        y += 3 * h + 10;
        for (int i = 0; i < rows.Length; i++)
        {
            var (label, key, toggle, stateKey) = rows[i];
            var b = new Button { Text = label, AccessibleName = label, Location = new Point(i % 2 == 0 ? col1 : col2, y), Size = new Size(w, h), TabIndex = tab++ };
            b.Click += (_, _) => Press(key, toggle, stateKey);
            _buttons.Add((b, label, key, toggle, stateKey));
            Controls.Add(b);
            if (i % 2 == 1) y += rowH;
        }
        if (rows.Length % 2 == 1) y += rowH;
        var close = new Button { Text = "Close", AccessibleName = "Close", Location = new Point(col1, y), Size = new Size(col2 + w - col1, h), TabIndex = tab };
        close.Click += (_, _) => Close();
        Controls.Add(close);
        CancelButton = close;
        ClientSize = new Size(col2 + w + 15, y + h + 15);

        _refresh.Tick += (_, _) => RefreshStates();
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); } };
        Shown += (_, _) => { RefreshStates(); _buttons[0].button.Focus(); _refresh.Start(); };
        FormClosing += (_, _) => { _refresh.Stop(); _refresh.Dispose(); if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow); };
    }

    /// <summary>
    /// A press is confirmed once (CORE-7): the screen reader reads the focused button's new name ("AP: Engaged",
    /// "HDG: On"), so the row it pressed is marked in MainForm's echo window with the value it should land on
    /// (as the PMDG and MD-11 Ctrl+P windows do); for a mode button the definition's set tells the FMA, which then
    /// leaves out the part that only repeats that mode. Side effects on other rows (YD with AP) and what the
    /// button cannot say ("ROL" when HDG goes off) still speak.
    /// </summary>
    private void Press(string key, bool toggle, string? stateKey)
    {
        double value = 1;
        if (toggle) value = (_sc.GetCachedVariableValue(key) ?? 0) > 0.5 ? 0 : 1;
        if (toggle) _markUiEcho?.Invoke(key, value);
        else if (stateKey == "C680_AT_STATUS")   // the AT button arms from Off or Disconnected, else disconnects
            _markUiEcho?.Invoke(stateKey, (_sc.GetCachedVariableValue(stateKey) ?? 0) >= 2 ? 1 : 2);
        var vars = _def.GetVariables();
        if (vars.TryGetValue(key, out var def)) _def.HandleUIVariableSet(key, value, def, _sc, _announcer);
        Task.Delay(400).ContinueWith(_ =>
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(RefreshStates); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        });
    }

    /// <summary>A key's cached value in its own row's words (ValueDescriptions), "--" before it is read.</summary>
    private string StateOf(string key)
    {
        var v = _sc.GetCachedVariableValue(key);
        if (v == null) return "--";
        if (_def.GetVariables().TryGetValue(key, out var d) && d.ValueDescriptions is { } words
            && words.TryGetValue(Math.Round(v.Value), out var word)) return word;
        return v.Value > 0.5 ? "On" : "Off";
    }

    /// <summary>One line per FMA slot, as the 757's window lists its FMA columns.</summary>
    private string FmaText() => string.Join(Environment.NewLine, _def.FmaStateRows);

    private void RefreshStates()
    {
        string fma = FmaText();
        if (_fma.Text != fma)
        {
            // Setting Text puts the caret back at the top: keep a reader on the line they were on.
            int line = _fma.Focused ? _fma.GetLineFromCharIndex(_fma.SelectionStart) : 0;
            _fma.Text = fma;
            if (_fma.Focused && _fma.Lines.Length > 0)
            {
                _fma.SelectionStart = _fma.GetFirstCharIndexFromLine(Math.Min(line, _fma.Lines.Length - 1));
                _fma.SelectionLength = 0;
            }
        }
        foreach (var (button, label, key, toggle, stateKey) in _buttons)
        {
            string text = label;
            if (stateKey != null) text = $"{label}: {StateOf(stateKey)}";
            else if (toggle) text = $"{label}: {StateOf(key)}";
            if (button.Text != text) { button.Text = text; button.AccessibleName = text; }
        }
    }
}
