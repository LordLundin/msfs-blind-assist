namespace MSFSBlindAssist.Accessibility;

/// <summary>How a line reached (or failed to reach) <see cref="ScreenReaderAnnouncer"/>.</summary>
public enum SpeechKind
{
    /// <summary><c>Announce</c>: spoken without interrupting (also a queued line leaving the queue).</summary>
    Polite,
    /// <summary><c>AnnounceImmediate</c>: spoken, interrupting whatever was being said.</summary>
    Interrupt,
    /// <summary><c>AnnounceWithQueue</c>: placed in the queue; a <see cref="Polite"/> line follows when it is spoken.</summary>
    Queued,
    /// <summary>Dropped by <see cref="ScreenReaderAnnouncer.Suppressed"/> before it was spoken or queued.</summary>
    Suppressed,
    /// <summary>Reported as <see cref="Polite"/> or <see cref="Interrupt"/>, then held back while a guidance cue
    /// speaks in the flare or the rollout (CUE-1); a <see cref="Released"/> line follows when it is spoken.</summary>
    Held,
    /// <summary>A held line now spoken, politely (CUE-1).</summary>
    Released,
    /// <summary>A held line dropped unspoken, out of date by its source's word (CUE-2).</summary>
    Dropped,
    /// <summary>Not a line: a hotkey the pilot pressed, as <see cref="DevSpeechTap.ReportKey"/> writes it.</summary>
    Key,
}

/// <summary>
/// The one hook the developer server (<c>Dev/DevServer</c>) uses to hear what the app says.
/// The developer driver cannot hear the screen reader, so every line handed to the announcer
/// is reported here first. With no observer attached (every normal run, and every Release
/// build, where the server never starts) this costs one null check per announcement.
/// It sees only the app's OWN speech: what a screen reader reads from a focused control
/// never passes through the announcer.
/// </summary>
public static class DevSpeechTap
{
    /// <summary>Set by the developer server while it runs; null otherwise.</summary>
    public static Action<SpeechKind, string>? Observer { get; set; }

    /// <summary>
    /// When true, the announcer records each line and then says nothing, so a developer
    /// driving the app does not talk over the person at the keyboard. Only the developer
    /// server sets it.
    /// </summary>
    public static bool Muted { get; set; }

    internal static void Report(SpeechKind kind, string message)
    {
        var observer = Observer;
        if (observer == null) return;
        try { observer(kind, message); } catch { /* a diagnostic hook must never break speech */ }
    }

    [DllImport("user32.dll")]
    private static extern int GetMessageTime();

    /// <summary>
    /// Records a hotkey as its WM_HOTKEY arrives, before it is acted on, so the lines it causes follow it. How long it
    /// waited for the window to take it tells a busy UI thread from a slow answer.
    /// </summary>
    internal static void ReportKey(IntPtr hotkeyLParam)
    {
        if (Observer == null) return;
        Report(SpeechKind.Key, KeyText(hotkeyLParam.ToInt64(), GetMessageTime(), Environment.TickCount));
    }

    /// <summary>A WM_HOTKEY's lParam (modifiers in the low word: 1 Alt, 2 Ctrl, 4 Shift; the key in the high) and how long it
    /// waited: both times are readings of the tick clock, which wraps.</summary>
    internal static string KeyText(long lParam, int pressedTick, int nowTick)
    {
        long modifiers = lParam & 0xFFFF;
        var code = (Keys)((lParam >> 16) & 0xFFFF);
        // Keys has two names for each bracket key; say the key itself.
        string key = code switch { Keys.OemOpenBrackets => "[", Keys.OemCloseBrackets => "]", _ => code.ToString() };
        return ((modifiers & 2) != 0 ? "Ctrl+" : "") + ((modifiers & 1) != 0 ? "Alt+" : "")
            + ((modifiers & 4) != 0 ? "Shift+" : "") + key
            + $" (waited {Math.Max(0, unchecked(nowTick - pressedTick))} ms)";
    }
}
