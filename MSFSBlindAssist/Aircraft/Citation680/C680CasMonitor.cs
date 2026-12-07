using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Polls the pilot PFD's CAS list once a second over its own Coherent client and speaks what
/// changed: each newly posted message, then each cleared one, as "Caution: FUEL IMBALANCE" /
/// "Caution cleared: …". Baseline-first (the first successful read is never spoken, so a
/// reconnect does not re-read the whole list), queued (never interrupts a callout), gated by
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

    public C680CasMonitor(ScreenReaderAnnouncer announcer, Func<string, bool> isClassMuted)
    {
        _announcer = announcer;
        _isClassMuted = isClassMuted;
    }

    /// <summary>The Ctrl+E switch. On by default.</summary>
    public bool Enabled { get; set; } = true;

    public IReadOnlyList<(string cls, string text)> Current => _current;

    /// <summary>The list has been read and the PFD is connected: a message posted now will be spoken (a fire light leaves its fire to it, [C680-47]).</summary>
    public bool IsReading => _baselined && _client?.IsConnected == true;

    /// <summary>Raised on the UI thread after every change to the list.</summary>
    public event Action? Changed;

    public void Start()
    {
        if (_client != null) return;
        _client = new CoherentDisplayClient("WTG3000_PFD_1", 1000, "coherent-c680-cas-agent.js");
        _client.RowsUpdated += OnRows;
        _client.Start();
    }

    private void OnRows(List<string> rows)
    {
        var next = rows.Select(C680CasDiff.ParseRow).ToList();
        var (posted, cleared) = C680CasDiff.Diff(_current, next);
        if (_baselined && Enabled)
        {
            foreach (var p in posted) if (!_isClassMuted(p.cls)) _announcer.Announce(C680CasDiff.Phrase(p.cls, p.text, posted: true), Held(p, posted: true));
            foreach (var c in cleared) if (!_isClassMuted(c.cls)) _announcer.Announce(C680CasDiff.Phrase(c.cls, c.text, posted: false), Held(c, posted: false));
        }
        _current = next;
        _baselined = true;
        Changed?.Invoke();
    }

    /// <summary>A message's line, held in the flare or rollout (CUE-2): its newest post or clear replaces the
    /// other, and it is said only while the list still agrees (a posted message still shown, a cleared one gone).</summary>
    internal HeldLine Held((string cls, string text) message, bool posted) => new()
    {
        Supersedes = $"{typeof(C680CasMonitor).FullName}:{message.cls}:{message.text}",
        StillTrue = () => _current.Contains(message) == posted,
    };

    public List<string> Lines() => C680CasDiff.Lines(_current);

    public void Dispose()
    {
        if (_client != null) { _client.RowsUpdated -= OnRows; _client.Dispose(); _client = null; }
    }
}
