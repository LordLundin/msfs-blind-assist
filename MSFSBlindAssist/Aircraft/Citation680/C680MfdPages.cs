using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The Alt+S Page list: the MFD pane selectors the touchscreen itself holds, read by the GTC agent's
/// <c>paneButtons()</c> from WT's component tree (<c>GtcDesignatedPaneButton</c>), never a fixed list.
/// MFD Home's selectors (Map, Traffic, Weather, Checklist where enabled) are pressed from Home; a
/// selector on another page (the vendor's Aircraft Systems synoptics) is pressed from Home, then that
/// page's own Home button (its title), then the selector. Pure, so it is testable without the aircraft.
/// </summary>
public static class C680MfdPages
{
    /// <summary>One pane selector as the agent read it.</summary>
    public sealed record Button(string View, string Page, string Label, bool Selected, bool Enabled);

    /// <summary>A Page list entry: the selector's own label, and the Home button that opens its page (null on Home).</summary>
    public sealed record Page(string Label, string? Via);

    private sealed class Reply
    {
        public bool ok { get; set; }
        public string? home { get; set; }
        public string? active { get; set; }
        public List<Item>? buttons { get; set; }
    }

    /// <summary>A read of the touchscreen: the home view's key, the view on top now, and the selectors of every open page.</summary>
    public sealed record Read(string Home, string Active, List<Button> Buttons)
    {
        /// <summary>The touchscreen shows MFD Home now: the only time opening Alt+S may walk it.</summary>
        public bool OnHome => Home.Length > 0 && Active == Home;

        /// <summary>A page other than Home is open now, so its selectors were read (the walk's purpose).</summary>
        public bool HasOtherPage => Buttons.Any(b => b.View != Home);
    }

    private sealed class Item
    {
        public string? view { get; set; }
        public string? page { get; set; }
        public string? label { get; set; }
        public bool selected { get; set; }
        public bool enabled { get; set; }
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The agent's reply; null when the touchscreen did not answer.</summary>
    public static Read? Parse(string? agentJson)
    {
        if (string.IsNullOrWhiteSpace(agentJson)) return null;
        try
        {
            var r = JsonSerializer.Deserialize<Reply>(agentJson, Json);
            if (r is not { ok: true }) return null;
            var list = (r.buttons ?? new List<Item>())
                .Where(b => !string.IsNullOrWhiteSpace(b.label))
                .Select(b => new Button(b.view ?? "", (b.page ?? "").Trim(), b.label!.Trim(), b.selected, b.enabled))
                .ToList();
            return new Read(r.home ?? "", r.active ?? "", list);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Folds a fresh read into what the session has seen: a page read now replaces its earlier
    /// buttons; a page not open now (Transient, so absent from the tree) keeps what was read when it
    /// was. Order: Home's first, then each other page's, each in the touchscreen's own order.
    /// </summary>
    public static List<Button> Merge(IReadOnlyList<Button> known, IReadOnlyList<Button> fresh)
    {
        var freshViews = new HashSet<string>(fresh.Select(b => b.View));
        var merged = known.Where(b => !freshViews.Contains(b.View)).ToList();
        merged.AddRange(fresh);
        return merged;
    }

    /// <summary>
    /// The Page list from the selectors seen: enabled ones only (MSFS 2020's vendor Checklist is a
    /// disabled plain button and never a selector), Home's first, one entry per label.
    /// </summary>
    public static List<Page> Pages(IEnumerable<Button> seen, string homeView)
    {
        var list = new List<Page>();
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordered = seen.Where(b => b.Enabled).OrderBy(b => b.View == homeView ? 0 : 1);
        foreach (var b in ordered)
        {
            if (!labels.Add(b.Label)) continue;
            string? via = b.View == homeView ? null : (b.Page.Length > 0 ? b.Page : null);
            if (b.View != homeView && via == null) continue;   // a page with no title cannot be reached from Home
            list.Add(new Page(b.Label, via));
        }
        return list;
    }

    /// <summary>
    /// Whether the pane already shows this page, from a read taken where its button lives. A pane
    /// selector that is selected opens its settings when pressed again (Map, then Map Settings), so a
    /// selected one is never pressed.
    /// </summary>
    public static bool IsShown(IEnumerable<Button> fresh, string label)
        => fresh.Any(b => b.Selected && string.Equals(b.Label, label, StringComparison.OrdinalIgnoreCase));
}
