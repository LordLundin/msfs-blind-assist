using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// One GMC 7200 button as a window shows it: its name, the panel row a press writes (<see cref="C680Commands.For"/>,
/// [C680-1]), whether the press toggles that row (the pick is the opposite of its state), the row its state is read
/// from when the press row has none of its own (VNAV, AT), and the Alt letter it carries in this window.
/// </summary>
public sealed record C680ModeButton(string Name, string Key, bool Toggle, string? StateKey, char Letter)
{
    /// <summary>
    /// The button's text with its mnemonic: the letter's first place in the name ("F&amp;LC"), or after it in brackets
    /// when the name has no such letter ("ALT (&amp;H)"), the Windows convention. The screen reader says the Alt key itself.
    /// </summary>
    public string Text
    {
        get
        {
            int at = Name.IndexOf(Letter.ToString(), StringComparison.OrdinalIgnoreCase);
            return at >= 0 ? Name.Insert(at, "&") : $"{Name} (&{char.ToUpperInvariant(Letter)})";
        }
    }

    /// <summary>The name the screen reader reads: the mnemonic's ampersand removed, and a bracketed letter dropped
    /// (the reader says "Alt+U" itself, <see cref="Forms.MnemonicLabel.Spoken"/>).</summary>
    public string Label => Forms.MnemonicLabel.Spoken(Text);

    /// <summary>The row whose words show the button's state, or null for a press with none (TO/GA, the disconnects).</summary>
    public string? StateRow => StateKey ?? (Toggle ? Key : null);
}

/// <summary>
/// The autopilot buttons each C680 window carries, with their Alt letters, as the Boeings, the 757 and the DA40 put
/// mode buttons in their Ctrl+A / H / S / V value windows and Alt letters on their Ctrl+P window
/// (C680-FINDINGS/autopilot-readouts-comparison.md): Alt+H hold, Alt+L level change, Alt+V vertical speed as the
/// Boeings choose them. Pure: the letters are pinned by tests, one per window, and the hotkey guide lists them.
/// </summary>
public static class C680ModeButtons
{
    // Each GMC button once: its name in the windows, the row it writes, whether a press toggles it, its state row.
    private static readonly (string Name, string Key, bool Toggle, string? StateKey)
        Ap = ("AP", "C680_AP_MASTER", true, null), Yd = ("YD", "C680_AP_YD", true, null),
        FdLeft = ("FD Left", "C680_AP_FD_L", true, null), FdRight = ("FD Right", "C680_AP_FD_R", true, null),
        Hdg = ("HDG", "C680_AP_HDG", true, null), Nav = ("NAV", "C680_AP_NAV", true, null),
        Apr = ("APR", "C680_AP_APR", true, null), Bc = ("BC", "C680_AP_BC", true, null),
        Alt = ("ALT", "C680_AP_ALT", true, null), Vs = ("VS", "C680_AP_VS", true, null),
        Flc = ("FLC", "C680_AP_FLC", true, null), Vnav = ("VNAV", "C680_AP_VNAV", false, "C680_AP_VNAV_STATE"),
        Toga = ("TO/GA", "C680_TOGA", false, null), At = ("AT", "C680_AT_ARM", false, "C680_AT_STATUS"),
        AtDisc = ("AT Disconnect", "C680_AT_DISC", false, null), ApDisc = ("AP Disconnect", "C680_AP_DISC", false, null),
        SpeedSource = ("Speed Source", "C680_AP_SPD_MANUAL", true, null),
        SpeedUnits = ("Speed Units", SkywardC680Definition.SpeedUnitsKey, false, SkywardC680Definition.SpeedUnitsRowKey);

    private static C680ModeButton With((string Name, string Key, bool Toggle, string? StateKey) b, char letter)
        => new(b.Name, b.Key, b.Toggle, b.StateKey, letter);

    /// <summary>The Ctrl+P window's buttons, in the GMC's order, each with its Alt letter.</summary>
    public static IReadOnlyList<C680ModeButton> AutopilotWindow { get; } = new[]
    {
        With(Ap, 'A'), With(Yd, 'Y'), With(FdLeft, 'F'), With(FdRight, 'R'),
        With(Hdg, 'H'), With(Nav, 'N'), With(Apr, 'P'), With(Bc, 'B'),
        With(Alt, 'E'), With(Vs, 'V'), With(Flc, 'L'), With(Vnav, 'G'),
        With(Toga, 'T'), With(At, 'U'), With(AtDisc, 'I'), With(ApDisc, 'D'),
        With(SpeedSource, 'M'),
    };

    /// <summary>The Ctrl+P window's Close button letter (Escape closes it too).</summary>
    public const char AutopilotWindowCloseLetter = 'C';

    /// <summary>The mode buttons of the Ctrl+A, Ctrl+H, Ctrl+S and Ctrl+V windows; none for any other action.</summary>
    public static IReadOnlyList<C680ModeButton> ForTargetWindow(HotkeyAction action) => action switch
    {
        HotkeyAction.FCUSetAltitude => new[] { With(Alt, 'H'), With(Flc, 'L'), With(Vs, 'V'), With(Vnav, 'N') },
        HotkeyAction.FCUSetHeading => new[] { With(Hdg, 'H'), With(Nav, 'N'), With(Apr, 'P'), With(Bc, 'B') },
        HotkeyAction.FCUSetSpeed => new[] { With(Flc, 'L'), With(SpeedSource, 'M'), With(SpeedUnits, 'U') },
        HotkeyAction.FCUSetVS => new[] { With(Vs, 'V'), With(Alt, 'H') },
        _ => Array.Empty<C680ModeButton>(),
    };

    /// <summary>The target windows that carry mode buttons.</summary>
    public static IReadOnlyList<HotkeyAction> TargetWindows { get; } =
        new[] { HotkeyAction.FCUSetAltitude, HotkeyAction.FCUSetHeading, HotkeyAction.FCUSetSpeed, HotkeyAction.FCUSetVS };
}
