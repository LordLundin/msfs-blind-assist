namespace MSFSBlindAssist.Accessibility;

/// <summary>
/// What becomes of a line <see cref="GuidanceCuePriority"/> holds while a guidance cue speaks (CUE-2), given by the
/// source that speaks it (<see cref="ScreenReaderAnnouncer.Announce(string, HeldLine)"/>), never read from its words.
/// A line with none is held and said as it came (CUE-1).
/// </summary>
public sealed record HeldLine
{
    /// <summary>The state this line reports. A later held line with the same key replaces it, and a held line that
    /// says what was last said under its key (the state went and came back while held) is dropped.</summary>
    public string? Supersedes { get; init; }

    /// <summary>A passing reading (a speed callout): out of date once held, so dropped rather than held.</summary>
    public bool DropWhenHeld { get; init; }

    /// <summary>Asked when the line is due: false drops it (a caution the CAS no longer shows). One that throws
    /// counts as true: a failing check never costs a line.</summary>
    public Func<bool>? StillTrue { get; init; }

    /// <summary>
    /// With <see cref="Supersedes"/>, for a source whose lines each say only the part of a state that changed: at
    /// release the held lines under the key (one a cue cut excepted: it is said again as it was) become one line, the
    /// one the OLDEST of them returns from this, asked then, so it can say everything that differs from what the
    /// pilot heard before the hold. Null or empty says nothing (the state came back). Asked under the gate's lock,
    /// possibly on another thread: read state, nothing more. One that throws says the newest line as it came.
    /// </summary>
    public Func<string?>? Recompose { get; init; }

    /// <summary>A state line: the newest held one replaces the others with the same key.</summary>
    public static HeldLine Replaces(string key) => new() { Supersedes = key };

    /// <summary>A line saying part of a state: the held lines under <paramref name="key"/> become the one line
    /// <paramref name="recompose"/> gives at release (see <see cref="Recompose"/>).</summary>
    public static HeldLine Recomposed(string key, Func<string?> recompose) => new() { Supersedes = key, Recompose = recompose };

    /// <summary>A change of one announced variable: its newest held value replaces the earlier ones.</summary>
    public static HeldLine ForVariable(string varKey) => Replaces("var:" + varKey);

    /// <summary>A passing reading, dropped when held.</summary>
    public static readonly HeldLine Passing = new() { DropWhenHeld = true };
}
