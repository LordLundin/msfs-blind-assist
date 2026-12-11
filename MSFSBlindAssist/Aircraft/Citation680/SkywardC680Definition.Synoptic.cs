using System.Text.Json;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;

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

    /// <summary>Press the seat's MFD touchscreen to the named page; returns what to tell the pilot when it could not.</summary>
    public async Task<string> SelectMfdPageAsync(string page)
    {
        string gtcId = "MFD" + (int)CurrentSeat;
        if (_windows.TryGetValue(gtcId, out var open) && !open.IsDisposed)
            return "Close the MFD touchscreen window first; it holds the touchscreen.";
        int index = C680Seat.GtcIndexFor(CurrentSeat, isMfd: true);
        using var gtc = new CoherentDisplayClient($"WTG3000_GTC_{index}", 5000, "coherent-gtc-agent.js");
        gtc.SetActive(false);
        gtc.Start();
        string r = await gtc.InvokeAsync("__MSFSBA_GTC.press('Home')");
        if (r.Length == 0) return "The MFD touchscreen did not answer.";
        await Task.Delay(400);
        if (page != "Checklist")
        {
            r = await gtc.InvokeAsync("__MSFSBA_GTC.press('Aircraft Systems')");
            if (r != "ok") return "Aircraft Systems is not on the touchscreen's home page.";
            await Task.Delay(400);
        }
        r = await gtc.InvokeAsync($"__MSFSBA_GTC.press('{page.Replace("'", "\\'")}')");
        if (r != "ok") return $"{page} is not available on the touchscreen.";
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
        ShowWindow("synoptic", () => new Forms.Citation680.C680SynopticForm(side, ScrapeMfdPaneAsync, SelectMfdPageAsync, ann));
        return true;
    }
}
