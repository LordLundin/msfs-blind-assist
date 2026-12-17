using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The CPDLC message call. The aircraft dings once and flashes the touchscreens' message button until the message
/// is dealt with; Blind Assist says "CPDLC message" when a message from the controller arrives, and
/// "CPDLC message waiting" again every <see cref="RepeatMs"/> for as long as a thread still flashes that button,
/// so a waiting message is never said once and lost (the owner 2026-12-17). The notice only, never the text: the
/// aircraft shows the text only once the button is pressed (the owner, same day). Everything comes from the MFD
/// agent's cpdlc() reply, which needs no page open: a message is new when its id was not in the reading before,
/// and waiting is the reply's count of threads in a state the button flashes for. The first reading, and the first
/// of a new agent session (the avionics reloaded, ids start again), take the messages there as seen; one still
/// waiting then is said as waiting. The pilot's own messages (downlinks) are never said. Pure: the definition feeds
/// it once a second and speaks what it returns.
/// </summary>
internal sealed class C680CpdlcMessages
{
    internal const string ArrivedLine = "CPDLC message";
    internal const string WaitingLine = "CPDLC message waiting";

    /// <summary>How long a waiting message goes unsaid before it is said again.</summary>
    internal const long RepeatMs = 30_000;

    private string? _session;         // the agent session the seen ids belong to; null before the first reading
    private HashSet<string> _seen = new(StringComparer.Ordinal);
    private long? _saidAtMs;          // when a line was last said while a message waited; null with none waiting

    /// <summary>The aircraft or the connection changed: the next reading is a baseline.</summary>
    public void Reset() { _session = null; _seen = new(StringComparer.Ordinal); _saidAtMs = null; }

    /// <summary>
    /// One reading at <paramref name="nowMs"/>. The line to say, or null: an arrival, else the reminder when a
    /// message has waited <see cref="RepeatMs"/> since the last line. An unreadable reply changes nothing, so a
    /// message that arrives while the MFD cannot be read is announced after.
    /// </summary>
    public string? Feed(string? agentJson, long nowMs)
    {
        if (string.IsNullOrWhiteSpace(agentJson)) return null;
        bool arrived = false;
        int waiting;
        try
        {
            using var doc = JsonDocument.Parse(agentJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True) return null;
            if (!root.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array) return null;
            waiting = root.TryGetProperty("waiting", out var w) && w.TryGetInt32(out int n) ? n : 0;
            string session = root.TryGetProperty("session", out var s) ? s.ToString() : "";
            bool baseline = _session == null || !string.Equals(_session, session, StringComparison.Ordinal);
            if (baseline) { _seen = new(StringComparer.Ordinal); _saidAtMs = null; }
            _session = session;
            foreach (var m in messages.EnumerateArray())
            {
                if (!m.TryGetProperty("id", out var id)) continue;
                if (!_seen.Add(id.ToString()) || baseline) continue;
                if (m.TryGetProperty("uplink", out var up) && up.ValueKind == JsonValueKind.True) arrived = true;
            }
        }
        catch (JsonException) { return null; }

        if (waiting <= 0)
        {
            _saidAtMs = null;
            return arrived ? ArrivedLine : null;   // a message that needs nothing more is still announced once
        }
        if (arrived) { _saidAtMs = nowMs; return ArrivedLine; }
        if (_saidAtMs is { } said && nowMs - said < RepeatMs) return null;
        _saidAtMs = nowMs;
        return WaitingLine;
    }
}
