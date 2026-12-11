using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Polls the pilot PFD's CAS list once a second over its own Coherent client and speaks what
/// changed: each newly posted message, then each cleared one, as "Caution: FUEL IMBALANCE" /
/// "Caution cleared: …". Baseline-first (the first successful read and the first after a power
/// loss say only their warnings and cautions, once; a reconnect keeps the baseline, so it never
/// re-reads the list), queued (never interrupts a callout), gated by
/// the Ctrl+E switch and by the four Ctrl+M severity rows. Created on the UI thread: the
/// client marshals RowsUpdated there.
/// </summary>
public sealed class C680CasMonitor : IDisposable
{
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly Func<string, bool> _isClassMuted;
    private CoherentDisplayClient? _client;
    private List<(string cls, string text)> _current = new();
    private bool _baselined;

    public C680CasMonitor(ScreenReaderAnnouncer announcer, Func<string, bool> isClassMuted, Func<bool?>? avionicsPowered = null)
    {
        _announcer = announcer;
        _isClassMuted = isClassMuted;
        _avionicsPowered = avionicsPowered;
    }

    /// <summary>The Ctrl+E switch. On by default.</summary>
    public bool Enabled { get; set; } = true;

    public IReadOnlyList<(string cls, string text)> Current => _current;

    /// <summary>The list has been read and the PFD is connected: a message posted now will be spoken (a fire light leaves its fire to it, [C680-47]).</summary>
    public bool IsReading => _baselined && _client?.IsConnected == true;

    /// <summary>The PFD is connected and its list is about to be read: the first read, or the one after a power loss.
    /// A light paired with a CAS message waits for it; a CAS that cannot be read (never connected, or lost) never makes it wait.</summary>
    public bool AwaitingFirstRead => _client?.IsConnected == true && (!_baselined || _rebaselineAfterPowerLoss);

    /// <summary>Raised on the UI thread after every change to the list.</summary>
    public event Action? Changed;

    public void Start()
    {
        if (_client != null) return;
        _client = new CoherentDisplayClient("WTG3000_PFD_1", 1000, "coherent-c680-cas-agent.js");
        _client.RowsUpdated += OnRows;
        _client.Start();
    }

    /// <summary>
    /// Runs one expression on the pilot PFD over this monitor's socket, the view's only one ([C680-4]): the touchscreen
    /// window's PFD Display stop reads the rest of the screen this way. "" when the PFD does not answer.
    /// </summary>
    public Task<string> InvokeAsync(string expression) => _client?.InvokeAsync(expression) ?? Task.FromResult("");

    private void OnRows(List<string> rows)
    {
        var next = rows.Select(C680CasDiff.ParseRow).ToList();
        // After a power loss the list the displays bring back is a new baseline, as at first power-up: its messages are
        // the state the aircraft woke in, not news (live 2026-12-09: six lines at battery on).
        if (_rebaselineAfterPowerLoss)
        {
            _current = next;
            if (next.Count > 0) { _rebaselineAfterPowerLoss = false; SpeakBaseline(next); }
            Changed?.Invoke();
            return;
        }
        if (!_baselined) SpeakBaseline(next);
        var (posted, cleared) = C680CasDiff.Diff(_current, next);
        if (_baselined && Enabled)
        {
            foreach (var p in posted) if (!_isClassMuted(p.cls)) _announcer.Announce(C680CasDiff.Phrase(p.cls, p.text, posted: true), Held(p, posted: true));
            // The whole list gone at once is either every message clearing or the displays losing power (battery off:
            // five "cleared" lines, live check 2026-12-06). Held until the avionics power row has had its delivery.
            if (next.Count == 0 && cleared.Count > 1 && _avionicsPowered != null) HoldWholeListClear(cleared);
            else SpeakCleared(cleared);
        }
        _current = next;
        _baselined = true;
        Changed?.Invoke();
    }

    /// <summary>A baseline's warnings and cautions, said once as posts (<see cref="C680CasDiff.BaselineAlerts"/>): the
    /// list's other lines are the state the aircraft woke in, never news.</summary>
    private void SpeakBaseline(List<(string cls, string text)> baseline)
    {
        if (!Enabled) return;
        foreach (var p in C680CasDiff.BaselineAlerts(baseline))
            if (!_isClassMuted(p.cls)) _announcer.Announce(C680CasDiff.Phrase(p.cls, p.text, posted: true), Held(p, posted: true));
    }

    private void SpeakCleared(IEnumerable<(string cls, string text)> cleared)
    {
        foreach (var c in cleared) if (!_isClassMuted(c.cls)) _announcer.Announce(C680CasDiff.Phrase(c.cls, c.text, posted: false), Held(c, posted: false));
    }

    /// <summary>How long a whole-list clear waits for the avionics power row: one batch (1 Hz) and a margin.</summary>
    internal const int PowerLossWaitMs = 1500;

    private readonly Func<bool?>? _avionicsPowered;

    /// <summary>A whole-list clear: said after <see cref="PowerLossWaitMs"/> unless the avionics have lost power by then, or
    /// the messages are back (a flicker); a clear the displays caused is no change on the aircraft (CORE-7).</summary>
    private void HoldWholeListClear(List<(string cls, string text)> cleared)
    {
        var t = new System.Windows.Forms.Timer { Interval = PowerLossWaitMs };
        t.Tick += (_, _) =>
        {
            t.Stop(); t.Dispose();
            if (_client == null) return;
            if (!SpeaksClear(_avionicsPowered!())) { if (_current.Count == 0) _rebaselineAfterPowerLoss = true; return; }
            if (Enabled) SpeakCleared(cleared.Where(c => !_current.Contains(c)));
        };
        t.Start();
    }

    private bool _rebaselineAfterPowerLoss;

    /// <summary>Whether a held whole-list clear is said: not when the avionics read unpowered. Pure.</summary>
    internal static bool SpeaksClear(bool? avionicsPowered) => avionicsPowered != false;

    /// <summary>A message's line, held in the flare or rollout (CUE-2): its newest post or clear replaces the
    /// other, and it is said only while the list still agrees (a posted message still shown, a cleared one gone).</summary>
    internal HeldLine Held((string cls, string text) message, bool posted) => new()
    {
        Supersedes = $"{typeof(C680CasMonitor).FullName}:{message.cls}:{message.text}",
        StillTrue = () => _current.Contains(message) == posted,
    };

    public List<string> Lines() => C680CasDiff.Lines(_current);

    /// <summary>
    /// Runs <paramref name="expression"/> on the pilot PFD's view over this monitor's socket, the one the view allows
    /// ([C680-4]); "" when not connected or on failure. Shift+5's speed bands are read this way.
    /// </summary>
    public async Task<string> InvokeAsync(string expression)
    {
        if (_client is not { IsConnected: true } client) return "";
        try { return await client.InvokeAsync(expression); }
        catch (Exception) { return ""; }
    }

    public void Dispose()
    {
        if (_client != null) { _client.RowsUpdated -= OnRows; _client.Dispose(); _client = null; }
    }
}
