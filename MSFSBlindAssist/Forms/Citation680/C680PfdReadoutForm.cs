using System.Runtime.InteropServices;

namespace MSFSBlindAssist.Forms.Citation680;

/// <summary>
/// The output Alt+P window: the PFD readout as one read-only list (the FMA rows, the autopilot line, the localizer
/// and glideslope pointers), as the 757's ADI window and the 737's PFD window list theirs. It reads on open, every
/// second while it shows, and on F5; the list is reconciled in place (<see cref="DisplayListBox"/>), so the cursor
/// stays on its row and only a changed row is re-read. A read that fails keeps the rows shown. Escape closes and
/// returns to the previous window. What the rows say is the definition's; this window only lays them out.
/// </summary>
public sealed class C680PfdReadoutForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly Func<Task<IReadOnlyList<string>>> _rows;
    private readonly DisplayListBox _list;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly IntPtr _previousWindow;
    private bool _busy;

    public C680PfdReadoutForm(string title, Func<Task<IReadOnlyList<string>>> rows)
    {
        _rows = rows ?? throw new ArgumentNullException(nameof(rows));
        _previousWindow = GetForegroundWindow();
        Text = title;
        AccessibleName = title;
        Size = new Size(560, 360);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        ShowInTaskbar = true;
        KeyPreview = true;

        _list = new DisplayListBox
        {
            Location = new Point(12, 12), Size = new Size(520, 300),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = "PFD", Name = "PFD", TabIndex = 0
        };
        _list.SetText("Reading the PFD…");
        Controls.Add(_list);

        _timer.Tick += async (_, _) => await RefreshAsync();
        KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            else if (e.KeyCode == Keys.F5) { e.Handled = true; e.SuppressKeyPress = true; await RefreshAsync(); }
        };
        Shown += async (_, _) => { _list.Focus(); await RefreshAsync(); _timer.Start(); };
        FormClosing += (_, _) => { _timer.Stop(); if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow); };
    }

    private async Task RefreshAsync()
    {
        if (_busy || IsDisposed) return;
        _busy = true;
        try
        {
            IReadOnlyList<string> rows;
            try { rows = await _rows(); }
            catch (Exception) { return; }
            if (IsDisposed || rows.Count == 0) return;
            _list.SetLines(rows);
            if (_list.SelectedIndex < 0 && _list.Items.Count > 0) _list.SelectedIndex = 0;
        }
        finally { _busy = false; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
