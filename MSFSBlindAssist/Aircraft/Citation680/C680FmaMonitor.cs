using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Speaks the autopilot's FMA changes. The data is the WT autopilot's own fma_data on the MFD view,
/// polled about four times a second by the definition's one MFD client ([C680-4], DBG-9: no socket
/// of its own), which pushes the agent's rows here on the UI thread whenever they change. A 100 ms
/// UI timer feeds the latest reading to <see cref="C680FmaAnnouncer"/> (baseline-first, 300 ms
/// settle) and speaks through the non-interrupting announce, as the Fenix, PMDG 737 and 757 FMA
/// announcers do. The Ctrl+M row "FMA Changes" mutes it. When the page has no FMA (another WT
/// version, the MFD reloading) it says nothing and logs the reason once.
/// </summary>
public sealed class C680FmaMonitor : IDisposable
{
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly CoherentDisplayClient _client;
    private readonly Func<bool> _isMuted;
    private readonly C680FmaAnnouncer _fma = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly HashSet<string> _logged = new(StringComparer.Ordinal);

    private C680FmaReading? _latest;
    private string _session = "";
    private bool _disposed;

    /// <summary>Created on the UI thread, with the client already started.</summary>
    public C680FmaMonitor(ScreenReaderAnnouncer announcer, CoherentDisplayClient client, Func<bool> isMuted)
    {
        _announcer = announcer;
        _client = client;
        _isMuted = isMuted;
        _client.RowsUpdated += OnRows;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    /// <summary>The whole FMA as the readable row and the Ctrl+P window show it.</summary>
    public string StateLine => _fma.Current is { } r ? C680FmaSpeech.Line(r) : "FMA not available";

    private void OnRows(List<string> rows)
    {
        if (_disposed) return;
        var data = C680FmaData.Parse(rows, out var unavailable);
        if (data is null)
        {
            _latest = null;
            LogOnce("unavailable:" + unavailable, $"C680 FMA not readable on the MFD view: {unavailable}. The FMA is not announced until it is.");
            return;
        }
        if (!data.AtAvailable) LogOnce("at", "C680 FMA: the autothrottle's FMA data (g3000_at_fma_data) is not on the MFD bus; its modes are not announced.");
        foreach (var mode in new[] { data.LateralActive, data.LateralArmed, data.VerticalActive, data.VerticalArmed, data.VerticalApproachArmed })
            if (mode.StartsWith('#') && !C680FmaText.Abbreviation.ContainsKey(mode))
                LogOnce("mode:" + mode, $"C680 FMA: autopilot mode {mode} has no name on the page; it is spoken as the number.");
        _session = data.Session;
        _latest = C680FmaText.Read(data);
    }

    private void Tick()
    {
        if (_disposed) return;
        var reading = _client.IsConnected ? _latest : null;
        string? text = _fma.Sample(reading, _session, _clock.ElapsedMilliseconds, _isMuted());
        if (text is not null) _announcer.Announce(text);
    }

    private void LogOnce(string key, string message)
    {
        if (_logged.Add(key)) Log.Warn("C680", message);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Dispose();
        _client.RowsUpdated -= OnRows;
    }
}
