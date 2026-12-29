using System.Diagnostics;
using System.Text;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// The developer server's variable routes: <c>/vars</c>, <c>/var</c> and <c>/lvar</c>. Every method
/// runs on the UI thread (the server calls them through OnUi/OnUiAsync, [DEV-3]); the awaits inside
/// resume there, so the UI thread is never blocked while the sim answers.
/// </summary>
internal sealed class DevVars
{
    private readonly IDevHost _host;

    public DevVars(IDevHost host) => _host = host;

    /// <summary>GET /vars?filter=S&amp;max=N: one line per variable, with what a panel row shows.</summary>
    public string List(DevRequest r)
    {
        string? filter = r.Q("filter");
        int max = int.TryParse(r.Q("max"), out int m) ? m : 500;
        var sb = new StringBuilder();
        int n = 0;
        foreach (var (key, def) in _host.Variables.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (filter != null && !key.Contains(filter, StringComparison.OrdinalIgnoreCase)
                && !def.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                && !def.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            if (n++ >= max) { sb.Append("# more; raise max=\n"); break; }
            sb.Append(Line(key, def, _host.CachedValue(key))).Append('\n');
        }
        return n == 0 ? "no variables match\n" : sb.ToString();
    }

    /// <summary>
    /// GET /var?key=K&amp;refresh=1&amp;wait=MS&amp;panel=P: one variable in detail. <c>refresh</c> asks
    /// the sim and WAITS (up to <c>wait</c>, default 2 s) for the answer; <c>panel</c> first does
    /// what opening that display panel does (<c>OnDisplayPanelShown</c>), which some display
    /// overrides need before they can read their sibling variables.
    /// </summary>
    public async Task<string> OneAsync(DevRequest r)
    {
        string? key = r.Q("key");
        if (key == null || !_host.Variables.TryGetValue(key, out var def)) return "error: no variable with that key\n";

        var sb = new StringBuilder();
        if (r.Q("panel") is { } panel)
        {
            if (_host.ShowDisplayPanel(panel) is { } err) return "error: " + err + "\n";
            sb.Append("  panel shown: ").Append(panel).Append('\n');
        }

        double? value = _host.CachedValue(key);
        string? refreshLine = null;
        if (r.Flag("refresh"))
        {
            int wait = DevVarText.Wait(r.Q("wait"));
            var clock = Stopwatch.StartNew();
            double? fresh = await _host.ReadFreshAsync(key, wait);
            refreshLine = DevVarText.RefreshLine(fresh, clock.ElapsedMilliseconds, wait);
            value = fresh ?? _host.CachedValue(key);
        }

        var head = new StringBuilder(Line(key, def, value)).Append('\n');
        var panels = _host.PanelsShowing(key);
        if (panels.Count > 0) head.Append("  on display panels: ").Append(string.Join(", ", panels)).Append('\n');
        head.Append("  sim name: ").Append(def.Name).Append("  type: ").Append(def.Type).Append("  units: ").Append(def.Units)
            .Append("  update: ").Append(def.UpdateFrequency).Append(def.IsAnnounced ? "  announced" : "").Append('\n');
        if (refreshLine != null) head.Append(refreshLine).Append('\n');
        return sb.Append(head).ToString();
    }

    /// <summary>
    /// GET /lvar?name=X&amp;unit=U&amp;wait=MS reads an L:var in a unit, once.
    /// POST /lvar?name=X&amp;unit=U&amp;value=V&amp;via=calc|def|app writes one, then reads it back.
    /// </summary>
    public async Task<string> LVarAsync(DevRequest r, bool post)
    {
        string? name = DevVarText.LVarName(r.Q("name"));
        if (name == null) return "error: name= is required (an L:var name, with or without L:, or A:NAME for a stock SimVar)\n";
        string unit = DevVarText.Unit(r.Q("unit"));
        int wait = DevVarText.Wait(r.Q("wait"));

        var sb = new StringBuilder();
        if (post)
        {
            if (!DevVarText.TryValue(r.Q("value") ?? (r.Body.Length > 0 ? r.Body.Trim() : null), out double value))
                return "error: value= is required, an invariant number (0.5, not 0,5)\n";
            if (!DevVarText.TryVia(r.Q("via"), out var via)) return "error: via= is calc (default), def or app\n";
            bool stock = name.StartsWith("A:", StringComparison.Ordinal);
            if (stock && via == DevLVarWrite.App) return "error: via=app writes L:vars only; use calc or def for an A: SimVar\n";
            if (_host.WriteLVar(via == DevLVarWrite.Calc ? name : DevVarText.DataDefName(name), value, unit, via) is { } refused)
                return "error: " + refused + "\n";
            sb.Append("wrote ").Append(DevVarText.Number(value)).Append(" (").Append(unit).Append(") to ").Append(name)
              .Append(" via ").Append(via).Append('\n');
            // A write lands a frame or more later; read back after a short settle, not the same frame.
            await Task.Delay(250);
        }

        var clock = Stopwatch.StartNew();
        double? read = await _host.ReadInUnitAsync(DevVarText.DataDefName(name), unit, wait);
        if (read is { } v)
            sb.Append(name).Append(" = ").Append(DevVarText.Number(v)).Append(" (").Append(unit).Append(")  after ")
              .Append(clock.ElapsedMilliseconds).Append(" ms\n");
        else
            sb.Append(name).Append(": no answer within ").Append(wait).Append(" ms (not connected, or the sim does not know the name or unit: see debug.log for a SimConnect exception)\n");
        if (post) sb.Append("  (a write can read back on the next read, not this one: read again to be sure)\n");
        return sb.ToString();
    }

    private string Line(string key, SimConnect.SimVarDefinition def, double? v)
    {
        string value = DevVarText.Number(v);
        string shows = v is { } x && _host.PanelText(key, def, x) is { } t ? $" shows \"{t}\"" : "";
        return $"{key} = {value}{shows}  ({def.DisplayName})";
    }
}
