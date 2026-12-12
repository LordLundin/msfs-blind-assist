using System.Globalization;
using MSFSBlindAssist.Utils;

namespace MSFSBlindAssist.Dev;

/// <summary>How <c>POST /lvar</c> writes a value.</summary>
internal enum DevLVarWrite
{
    /// <summary>MobiFlight calculator, <c>V (&gt;L:NAME, unit)</c>: the path FBW L:vars need ([DBG-1]).</summary>
    Calc,

    /// <summary>A SimConnect data-definition write in the unit (SetSimVar on <c>L:NAME</c>).</summary>
    DataDef,

    /// <summary>The app's own <c>SetLVar</c>, routing and all (unit "number").</summary>
    App,
}

/// <summary>The developer server's variable routes' pure parts: parsing and wording, testable without a sim.</summary>
internal static class DevVarText
{
    public const int DefaultWaitMs = 2000;
    public const int MaxWaitMs = 10000;

    /// <summary>A value as the server prints it: round-trip, invariant, or "(no value)".</summary>
    public static string Number(double? v) =>
        v is { } x ? x.ToString("R", CultureInfo.InvariantCulture) : "(no value)";

    /// <summary><c>wait=</c> in ms, clamped to 0..<see cref="MaxWaitMs"/>; missing or unreadable gives <see cref="DefaultWaitMs"/>.</summary>
    public static int Wait(string? q) =>
        int.TryParse(q, NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) ? Math.Clamp(w, 0, MaxWaitMs) : DefaultWaitMs;

    /// <summary>
    /// The L:var's full name: <c>NAME</c> and <c>L:NAME</c> both give <c>L:NAME</c>; an indexed
    /// <c>L:1:NAME</c> is kept as written (a different variable from <c>L:NAME</c>, [DBG-2]).
    /// A stock SimVar is asked for as <c>A:NAME</c> and kept so: without the prefix every name
    /// is an L:var (2026-12-12, <c>PLANE ALTITUDE</c> read as an unset L:var, 0). Null for an empty name.
    /// </summary>
    public static string? LVarName(string? name)
    {
        string n = (name ?? "").Trim();
        if (n.StartsWith("A:", StringComparison.OrdinalIgnoreCase))
            return n.Length > 2 ? "A:" + n[2..] : null;
        if (n.StartsWith("L:", StringComparison.OrdinalIgnoreCase)) n = n[2..];
        return n.Length == 0 ? null : "L:" + n;
    }

    /// <summary>The name as a SimConnect data definition takes it: a stock SimVar loses its <c>A:</c>.</summary>
    public static string DataDefName(string name) =>
        name.StartsWith("A:", StringComparison.Ordinal) ? name[2..] : name;

    /// <summary>The unit, "number" when none is given.</summary>
    public static string Unit(string? unit) => string.IsNullOrWhiteSpace(unit) ? "number" : unit.Trim();

    /// <summary>A value from the URL: invariant ("0.5"), never the PC's culture ([CORE-17]).</summary>
    public static bool TryValue(string? s, out double value) => NumberParsing.TryParseExternal(s, out value);

    public static bool TryVia(string? via, out DevLVarWrite write)
    {
        switch ((via ?? "calc").Trim().ToLowerInvariant())
        {
            case "calc": write = DevLVarWrite.Calc; return true;
            case "def": write = DevLVarWrite.DataDef; return true;
            case "app": write = DevLVarWrite.App; return true;
            default: write = DevLVarWrite.Calc; return false;
        }
    }

    /// <summary>
    /// The calculator write of <paramref name="value"/> to <paramref name="lvarName"/> (an
    /// <c>L:</c> name) in <paramref name="unit"/>: invariant fixed-point, never scientific
    /// notation or a comma decimal, which the RPN parser rejects ([VAR-5]).
    /// </summary>
    public static string CalcWrite(string lvarName, double value, string unit) =>
        value.ToString("0.################", CultureInfo.InvariantCulture) + " (>" + lvarName + ", " + unit + ")";

    /// <summary>The refresh line of <c>/var?refresh=1</c>.</summary>
    public static string RefreshLine(double? fresh, long elapsedMs, int waitMs) =>
        fresh is { } v
            ? string.Create(CultureInfo.InvariantCulture, $"  refresh: fresh value {Number(v)} after {elapsedMs} ms")
            : string.Create(CultureInfo.InvariantCulture, $"  refresh: NO answer within {waitMs} ms; the value above is the old cached one");
}
