using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Decides when a change of the C680 FMA is heard, as the Fenix FMA announcer does ([FNX-42]): a pure
/// state machine with the clock passed in. It compares <see cref="C680FmaReading"/>, the FMA as the
/// pilot would hear it. The first reading after a start, after the FMA was unreadable, or from a new
/// agent session (a reconnect or a panel reload re-installs the agent) is the silent baseline; a
/// change is spoken once the reading it changed to has held <see cref="SettleMs"/>, so changes that
/// land together are one line and a mode that flickers through another says only where it settled;
/// a change that reverts inside the settle says nothing; a muted announcer keeps tracking and speaks
/// nothing. Not thread-safe: the monitor's UI-thread timer is its one caller.
/// </summary>
internal sealed class C680FmaAnnouncer
{
    public const long SettleMs = 300;

    private readonly FenixChannelSettle<C680FmaReading> _settle = new(SettleMs);
    private C680FmaReading? _baseline;
    private string _session = "";

    /// <summary>What the pilot last heard, or the baseline: the readable row's state.</summary>
    public C680FmaReading? Current => _baseline;

    /// <summary>The text to speak now, or null. <paramref name="reading"/> null means the FMA could not be read.</summary>
    public string? Sample(C680FmaReading? reading, string session, long nowMs, bool muted)
    {
        if (reading is null) { Forget(); return null; }
        if (_baseline is not null && session != _session) Forget();

        if (_baseline is null)
        {
            _baseline = reading;
            _session = session;
            return null;
        }

        if (reading.Equals(_baseline))
        {
            _settle.Clear();
            return null;
        }

        if (!_settle.Held(reading, nowMs)) return null;

        string? text = C680FmaSpeech.Change(_baseline, reading);
        _baseline = reading;
        return muted ? null : text;
    }

    private void Forget()
    {
        _baseline = null;
        _settle.Clear();
    }
}
