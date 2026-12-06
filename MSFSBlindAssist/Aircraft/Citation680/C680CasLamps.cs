namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>What the CAS does about a light's message right now ([C680-47]).</summary>
public enum C680CasView
{
    /// <summary>The CAS cannot say it: unread, its call-outs off (Ctrl+E), or that message's class muted in Ctrl+M.</summary>
    CannotSpeak,
    /// <summary>The CAS shows the light's message and says it: the CAS line is the one voice.</summary>
    Shows,
    /// <summary>The CAS reads and speaks, but does not show the light's message (yet: its debounce and the 1 Hz poll).</summary>
    DoesNotShow,
}

/// <summary>
/// The lights the CAS has a message for, said once between them ([C680-47]). The definition speaks these lights
/// itself, never through MainForm's generic path: that path's baseline is seeded only by the updates it sees, so
/// after a cycle the CAS voiced (the definition consumed both changes) the next "Lit" was the generic baseline and
/// was dropped, while the "Out" after it spoke (live check 2026-12-06, 21b). Here each light keeps its own last
/// state, starting Out. Pure and clocked by the caller.
/// </summary>
public sealed class C680CasLampVoice
{
    private readonly Dictionary<string, bool> _lit = new(StringComparer.Ordinal);
    private readonly HashSet<string> _saidLit = new(StringComparer.Ordinal);

    /// <summary>
    /// A delivered state of <paramref name="key"/>: what to say now, in order ("Lit", "Out"), each true for Lit.
    /// Lit speaks when the CAS cannot say it; Out speaks when the light itself said Lit, or the CAS cannot say the clear.
    /// </summary>
    public IReadOnlyList<bool> Deliver(string key, bool lit, C680CasView view)
    {
        bool was = _lit.TryGetValue(key, out var w) && w;
        _lit[key] = lit;
        if (lit == was) return Array.Empty<bool>();
        if (lit)
        {
            if (view != C680CasView.CannotSpeak) return Array.Empty<bool>();
            _saidLit.Add(key);
            return new[] { true };
        }
        bool said = _saidLit.Remove(key);
        return said || view == C680CasView.CannotSpeak ? new[] { false } : Array.Empty<bool>();
    }

    public void Reset()
    {
        _lit.Clear();
        _saidLit.Clear();
    }
}
