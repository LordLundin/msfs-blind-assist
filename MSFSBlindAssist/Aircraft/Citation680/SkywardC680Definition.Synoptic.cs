using System.Text.Json;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The MFD synoptic and checklist reader (Alt+S). Reads the crew seat's MFD half through the
/// definition's one MFD client; selects a page by pressing the seat's MFD touchscreen (GTC 2
/// or 3) through a short-lived client — Home, Aircraft Systems, the page (Checklist sits on
/// Home). The touchscreen has one inspector socket: while its own window is open the
/// selection is refused out loud rather than fought over.
/// </summary>
public partial class SkywardC680Definition
{
    private static readonly JsonSerializerOptions PaneJson = new() { PropertyNameCaseInsensitive = true };
    private sealed class PaneResult
    {
        public bool ok { get; set; }
        public string? error { get; set; }
        public List<string>? rows { get; set; }
        /// <summary>Set when the pane is the navigation map: its Flight Plan Text inset.</summary>
        public C680FlightPlanText.Inset? fpl { get; set; }
    }

    /// <summary>
    /// The crew seat's MFD half: "Pane: Electrical" then the pane's lines; empty when the MFD does not
    /// answer. On the navigation map the lines are its Flight Plan Text inset (<see cref="C680FlightPlanText"/>).
    /// </summary>
    public async Task<List<string>> ScrapeMfdPaneAsync()
    {
        string side = CurrentSeat == C680Seat.Side.Copilot ? "right" : "left";
        string raw = await MfdClient.InvokeAsync($"__MSFSBA_C680_EIS ? __MSFSBA_C680_EIS.pane('{side}') : ''");
        if (string.IsNullOrEmpty(raw)) return new List<string>();
        try
        {
            var r = JsonSerializer.Deserialize<PaneResult>(raw, PaneJson);
            if (r?.ok != true) return new List<string>();
            var rows = r.rows ?? new List<string>();
            if (r.fpl != null) rows.AddRange(C680FlightPlanText.Compose(r.fpl));
            return rows;
        }
        catch { return new List<string>(); }
    }

    // ---- The Page list: the touchscreen's own pane selectors (C680MfdPages) ----------------------
    // The one fixed name (agreed with the user 2026-12-11): the MFD Home button whose page holds the
    // vendor's synoptic selectors. That page is Transient, so its selectors are in WT's component tree
    // only while it is open; every listed entry and its label come from the touchscreen.
    private const string SynopticsPageButton = "Aircraft Systems";
    private List<C680MfdPages.Button> _mfdSelectors = new();
    private string _mfdHomeView = "";
    private readonly object _mfdSelectorsLock = new();

    public override void OnSwitchedAway()
    {
        lock (_mfdSelectorsLock) { _mfdSelectors = new(); _mfdHomeView = ""; }
        base.OnSwitchedAway();
    }

    private bool MfdTouchscreenWindowOpen()
        => _windows.TryGetValue("MFD" + (int)CurrentSeat, out var open) && !open.IsDisposed;

    private CoherentDisplayClient OpenMfdTouchscreen()
    {
        var gtc = new CoherentDisplayClient($"WTG3000_GTC_{C680Seat.GtcIndexFor(CurrentSeat, isMfd: true)}", 5000, "coherent-gtc-agent.js");
        gtc.SetActive(false);
        gtc.Start();
        return gtc;
    }

    /// <summary>Reads the touchscreen's pane selectors and folds them into what the session has seen.</summary>
    private async Task<C680MfdPages.Read?> LearnMfdSelectorsAsync(CoherentDisplayClient gtc)
    {
        var read = C680MfdPages.Parse(await gtc.InvokeAsync("__MSFSBA_GTC.paneButtons ? __MSFSBA_GTC.paneButtons() : ''"));
        if (read == null) return null;
        lock (_mfdSelectorsLock)
        {
            _mfdSelectors = C680MfdPages.Merge(_mfdSelectors, read.Buttons);
            if (read.Home.Length > 0) _mfdHomeView = read.Home;
        }
        return read;
    }

    private List<C680MfdPages.Page> KnownMfdPages()
    {
        lock (_mfdSelectorsLock) return C680MfdPages.Pages(_mfdSelectors, _mfdHomeView);
    }

    /// <summary>
    /// The Alt+S Page list. Reads the selectors without a press; when the synoptics page's selectors are
    /// not known yet and the touchscreen already shows MFD Home, walks Home, that page, Home once to read
    /// them. Never walks from another page (the pilot may be using it) nor while the touchscreen window
    /// holds the touchscreen; then it lists what is known and tries again the next time.
    /// </summary>
    public async Task<List<C680MfdPages.Page>> ListMfdPagesAsync()
    {
        if (MfdTouchscreenWindowOpen()) return KnownMfdPages();
        try
        {
            using var gtc = OpenMfdTouchscreen();
            var read = await LearnMfdSelectorsAsync(gtc);
            bool knowsOther;
            lock (_mfdSelectorsLock) knowsOther = _mfdSelectors.Any(b => b.View != _mfdHomeView);
            if (read is { OnHome: true } && !knowsOther)
            {
                if (await gtc.InvokeAsync($"__MSFSBA_GTC.press('{SynopticsPageButton}')") == "ok")
                {
                    await Task.Delay(400);
                    await LearnMfdSelectorsAsync(gtc);
                    await gtc.InvokeAsync("__MSFSBA_GTC.press('Home')");
                }
            }
        }
        catch (Exception ex) { Log.Warn("C680", $"MFD page list: {ex.Message}"); }
        return KnownMfdPages();
    }

    /// <summary>Press the seat's MFD touchscreen to the given pane page; returns what to tell the pilot when it could not.</summary>
    public async Task<string> SelectMfdPageAsync(C680MfdPages.Page page)
    {
        if (MfdTouchscreenWindowOpen())
            return "Close the MFD touchscreen window first; it holds the touchscreen.";
        using var gtc = OpenMfdTouchscreen();
        string r = await gtc.InvokeAsync("__MSFSBA_GTC.press('Home')");
        if (r.Length == 0) return "The MFD touchscreen did not answer.";
        await Task.Delay(400);
        if (page.Via != null)
        {
            r = await gtc.InvokeAsync($"__MSFSBA_GTC.press('{page.Via.Replace("'", "\\'")}')");
            if (r != "ok") return $"{page.Via} is not on the touchscreen's home page.";
            await Task.Delay(400);
        }
        // A selector already selected opens its settings when pressed (Map, then Map Settings): press
        // only when the pane does not show it yet.
        var read = await LearnMfdSelectorsAsync(gtc);
        if (read == null || !C680MfdPages.IsShown(read.Buttons, page.Label))
        {
            r = await gtc.InvokeAsync($"__MSFSBA_GTC.press('{page.Label.Replace("'", "\\'")}')");
            if (r != "ok") return $"{page.Label} is not available on the touchscreen.";
        }
        // Leave the touchscreen on MFD Home, not on Aircraft Systems where the selection walked it:
        // the pilot's next Alt+M opens there (the user's choice, 2026-12-03). The MFD pane keeps
        // the page just selected; Home on the touchscreen does not change it.
        await Task.Delay(400);
        await gtc.InvokeAsync("__MSFSBA_GTC.press('Home')");
        return "";
    }

    private bool HandleSynopticHotkey(HotkeyAction action, ScreenReaderAnnouncer ann, HotkeyManager hk)
    {
        if (action != HotkeyAction.ReadDisplayLowerECAM) return false;   // Alt+S
        hk.ExitOutputHotkeyMode();
        string side = CurrentSeat == C680Seat.Side.Copilot ? "right" : "left";
        ShowWindow("synoptic", () => new Forms.Citation680.C680SynopticForm(side, ScrapeMfdPaneAsync, ListMfdPagesAsync, SelectMfdPageAsync, ann));
        return true;
    }
}
