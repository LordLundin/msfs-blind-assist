using System.Runtime.InteropServices;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;

namespace MSFSBlindAssist.Forms.Citation680;

/// <summary>
/// The Alt+S window: one MFD half (the crew seat's) as a list — the pane's title then its
/// content in reading order — refreshed in place every 1.5 s. The Page combo lists the pane
/// selectors the MFD touchscreen itself holds (read as the window opens, <see cref="C680MfdPages"/>:
/// MFD Home's Map, Traffic, Weather, the Aircraft Systems synoptics) and selects one by pressing
/// the touchscreen's own buttons. F5 re-reads, Escape closes.
/// </summary>
public sealed class C680SynopticForm : Form
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly Func<Task<List<string>>> _paneRows;
    private readonly Func<Task<List<C680MfdPages.Page>>> _listPages;
    private readonly Func<C680MfdPages.Page, Task<string>> _selectPage;
    private List<C680MfdPages.Page> _pages = new();
    private bool _filling;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly DisplayListBox _box;
    private readonly ComboBox _page;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1500 };
    private readonly IntPtr _previousWindow;
    private bool _busy;

    public C680SynopticForm(string sideName, Func<Task<List<string>>> paneRows, Func<Task<List<C680MfdPages.Page>>> listPages,
        Func<C680MfdPages.Page, Task<string>> selectPage, ScreenReaderAnnouncer announcer)
    {
        _paneRows = paneRows; _listPages = listPages; _selectPage = selectPage; _announcer = announcer;
        _previousWindow = GetForegroundWindow();
        Text = $"Citation Sovereign+ MFD, {sideName} pane";
        Size = new Size(600, 520);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        MinimizeBox = true; ShowInTaskbar = true; KeyPreview = true;

        var label = new Label { Text = "Page", AutoSize = true, Location = new Point(12, 14) };
        _page = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(60, 10), Width = 200, AccessibleName = "Page", TabIndex = 1 };
        _page.Items.Add("(as shown)");
        _page.SelectedIndex = 0;
        _page.SelectedIndexChanged += async (_, _) =>
        {
            if (_filling || _page.SelectedIndex <= 0 || _page.SelectedIndex > _pages.Count) return;
            await SelectAsync(_pages[_page.SelectedIndex - 1]);
        };

        _box = new DisplayListBox
        {
            Location = new Point(12, 44), Size = new Size(560, 420), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            Font = new Font("Consolas", 10f), AccessibleName = "MFD pane", TabIndex = 0
        };
        _box.SetText("Reading the MFD…");
        Controls.Add(label); Controls.Add(_page); Controls.Add(_box);

        _timer.Tick += async (_, _) => await RefreshAsync();
        KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            else if (e.KeyCode == Keys.F5) { e.Handled = true; await RefreshAsync(); }
        };
        Shown += async (_, _) => { _box.Focus(); await RefreshAsync(); _timer.Start(); await FillPagesAsync(); };
        FormClosing += (_, _) => { _timer.Stop(); _timer.Dispose(); if (_previousWindow != IntPtr.Zero) SetForegroundWindow(_previousWindow); };
    }

    /// <summary>The Page combo from the touchscreen's own selectors; "(as shown)" stays first and selected.</summary>
    private async Task FillPagesAsync()
    {
        List<C680MfdPages.Page> pages;
        _busy = true;   // the list may walk the touchscreen: no pane read or selection meanwhile
        try { pages = await _listPages(); } catch { pages = new(); }
        finally { _busy = false; }
        if (IsDisposed) return;
        _filling = true;
        try
        {
            _pages = pages;
            _page.Items.Clear();
            _page.Items.Add("(as shown)");
            foreach (var p in pages) _page.Items.Add(p.Label);
            _page.SelectedIndex = 0;
        }
        finally { _filling = false; }
    }

    private async Task SelectAsync(C680MfdPages.Page page)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            string result = await _selectPage(page);
            if (result.Length > 0) _announcer.AnnounceImmediate(result);
            await Task.Delay(600);
        }
        finally { _busy = false; }
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_busy || IsDisposed) return;
        List<string> rows;
        try { rows = await _paneRows(); } catch { rows = new List<string>(); }
        if (IsDisposed) return;
        if (rows.Count == 0) { if (_box.Items.Count <= 1) _box.SetText("The MFD is not answering (dark, or another window holds it)."); return; }
        int keep = _box.SelectedIndex;
        _box.SetLines(rows);
        if (keep >= 0 && keep < _box.Items.Count && _box.SelectedIndex < 0) _box.SelectedIndex = keep;
        if (_box.SelectedIndex < 0 && _box.Items.Count > 0) _box.SelectedIndex = 0;
    }
}
