using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The CPDLC message call ("CPDLC message: CLIMB MAINTAIN FL410"), said once when a message from the controller
/// arrives (the owner 2026-12-17: the aircraft only dings and flashes the touchscreens' message button). The
/// messages are the aircraft's own threads, from the MFD agent's cpdlc() reply, which needs no page open. A
/// message is new when its id was not in the reading before; the first reading, and the first of a new agent
/// session (the avionics reloaded, ids start again), are silent baselines. The pilot's own messages (downlinks)
/// are never said. Pure: the definition feeds it once a second and speaks what it returns.
/// </summary>
internal sealed class C680CpdlcMessages
{
    private string? _session;         // the agent session the seen ids belong to; null before the first reading
    private HashSet<string> _seen = new(StringComparer.Ordinal);

    /// <summary>The aircraft or the connection changed: the next reading is a baseline.</summary>
    public void Reset() { _session = null; _seen = new(StringComparer.Ordinal); }

    /// <summary>
    /// One reading. The lines to say, oldest first; empty for a baseline, an unreadable reply or nothing new.
    /// An unreadable reply changes nothing, so a message that arrives while the MFD cannot be read is said after.
    /// </summary>
    public IReadOnlyList<string> Feed(string? agentJson)
    {
        if (string.IsNullOrWhiteSpace(agentJson)) return [];
        var lines = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(agentJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True) return [];
            if (!root.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array) return [];
            string session = root.TryGetProperty("session", out var s) ? s.ToString() : "";
            bool baseline = _session == null || !string.Equals(_session, session, StringComparison.Ordinal);
            if (baseline) _seen = new(StringComparer.Ordinal);
            _session = session;
            foreach (var m in messages.EnumerateArray())
            {
                if (!m.TryGetProperty("id", out var id)) continue;
                if (!_seen.Add(id.ToString()) || baseline) continue;
                if (!m.TryGetProperty("uplink", out var up) || up.ValueKind != JsonValueKind.True) continue;
                lines.Add(Compose(FirstLine(m)));
            }
        }
        catch (JsonException) { return []; }
        return lines;
    }

    internal static string Compose(string firstLine) => firstLine.Length == 0 ? "CPDLC message" : "CPDLC message: " + firstLine;

    private static string FirstLine(JsonElement message)
    {
        if (!message.TryGetProperty("lines", out var lines) || lines.ValueKind != JsonValueKind.Array) return "";
        foreach (var line in lines.EnumerateArray())
        {
            string text = (line.GetString() ?? "").Trim();
            if (text.Length > 0) return text;
        }
        return "";
    }
}
