using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The MFD touchscreen's System Tests page (Utilities, Initialization, System Tests), run for the First Officer through
/// the touchscreen agent the way a press does, the result read off the page (the owner, 2026-12-16). The page is the
/// vendor's (SovereignGtcPlugins.js 1.0.7, read 2026-12-16): one value button per test, its label the test's name
/// followed by its state in the page's own words (<c>renderSystemTestStateValue</c>): "___" not run (the agent reads
/// "blank"), "Done" or "Pass" passed, "Fail", "In Progress" while it runs, "Completed".
///
/// The tests are the buttons the page shows, in its order, never a list kept here. Most end by themselves (6 to 15
/// seconds, then the stall warning's shaker check); Engine Fire and Smoke Detect run until the pilot presses them again,
/// so a test still running after <see cref="EndsByItselfSeconds"/> is pressed once more to end it. Pressing a timed test
/// while it runs would end it early as passed, so nothing is pressed again before then.
/// </summary>
internal static class C680SystemTests
{
    public const string PageTitle = "System Tests";

    /// <summary>The way to the page from anywhere, by the buttons' own labels: the bar's Home, then Utilities,
    /// Initialization and its System Tests task (the vendor's label, "System\nTests").</summary>
    public static readonly IReadOnlyList<string> PathToPage = new[] { "Home", "Utilities", "Initialization", PageTitle };

    /// <summary>A timed test has ended by then; one still running waits for the pilot's second press.</summary>
    public const int EndsByItselfSeconds = 30;
    /// <summary>The longest a test may take after its second press.</summary>
    public const int GiveUpSeconds = 60;
    public const int PollMs = 500, PressSettleMs = 700;
    /// <summary>How long a pressed test may take to show "In Progress".</summary>
    public const int StartSeconds = 3;

    public enum State { NotRun, Running, Passed, Failed }

    /// <summary>The page's state words, as the agent reads them ("___" reads "blank").</summary>
    private static readonly (string Word, State State)[] Words =
    {
        ("In Progress", State.Running), ("blank", State.NotRun), ("Done", State.Passed), ("Pass", State.Passed),
        ("Completed", State.Passed), ("Fail", State.Failed),
    };

    /// <summary>One test button: its name, its state, whether it can be pressed, and its full label to press by.</summary>
    public sealed record Test(string Name, State State, bool Enabled, string Label);

    /// <summary>The page title from a scrape's rows ("Page: System Tests"), "" when none. Pure.</summary>
    public static string TitleOf(IReadOnlyList<string> rows)
        => rows.FirstOrDefault(r => r.StartsWith("Page: ", StringComparison.Ordinal))?["Page: ".Length..].Trim() ?? "";

    /// <summary>The test buttons of a scrape's rows: every button whose label ends in a state word. Pure.</summary>
    public static IReadOnlyList<Test> TestsOf(IReadOnlyList<string> rows)
    {
        var tests = new List<Test>();
        foreach (string row in rows)
        {
            if (!row.StartsWith('[')) continue;
            int close = row.LastIndexOf(']');
            if (close < 0) continue;
            string label = row[1..close];
            bool enabled = !row[close..].Contains("(disabled)", StringComparison.Ordinal);
            foreach (var (word, state) in Words)
                if (label.EndsWith(" " + word, StringComparison.Ordinal))
                {
                    tests.Add(new Test(label[..^(word.Length + 1)].Trim(), state, enabled, label));
                    break;
                }
        }
        return tests;
    }

    /// <summary>The rows of the agent's scrape answer; empty for an error or no answer. Pure.</summary>
    public static IReadOnlyList<string> RowsOf(string scrape)
    {
        if (string.IsNullOrWhiteSpace(scrape)) return Array.Empty<string>();
        try
        {
            using var doc = JsonDocument.Parse(scrape);
            if (!doc.RootElement.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array) return Array.Empty<string>();
            return rows.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.String).Select(r => r.GetString()!).ToList();
        }
        catch (JsonException) { return Array.Empty<string>(); }
    }

    /// <summary>"Stall Warn test: passed." — a test's result as said.</summary>
    public static string ResultLine(string name, State state) => state switch
    {
        State.Passed => $"{name} test: passed.",
        State.Failed => $"{name} test: failed.",
        State.Running => $"{name} test: still in progress.",
        _ => $"{name} test: did not run.",
    };

    /// <summary>
    /// Opens the page and runs every test it shows, saying each result as it comes; then goes back Home. False (nothing
    /// said) when the page cannot be reached: the touchscreen not connected or not powered, or a button on the way missing.
    /// </summary>
    public static async Task<bool> RunAsync(Func<string, Task<string>> invoke, Action<string> say, CancellationToken stop)
    {
        async Task<IReadOnlyList<string>> Scrape() => RowsOf(await invoke("__MSFSBA_GTC.scrape()"));
        async Task<bool> Press(string label) => await invoke($"__MSFSBA_GTC.press({JsonSerializer.Serialize(label)})") == "ok";

        var rows = await Scrape();
        if (rows.Count == 0 || rows.Contains("Screen: off")) return false;
        if (TitleOf(rows) != PageTitle)
        {
            foreach (string button in PathToPage)
            {
                if (!await Press(button) && button != PathToPage[0]) return false;
                await Task.Delay(PressSettleMs, stop);
            }
            rows = await Scrape();
            if (TitleOf(rows) != PageTitle) return false;
        }

        foreach (var first in TestsOf(rows))
        {
            stop.ThrowIfCancellationRequested();
            if (!first.Enabled) { say($"{first.Name} test: not available."); continue; }
            if (!await Press(first.Label)) { say($"{first.Name} test: did not run."); continue; }
            var start = DateTime.UtcNow;
            bool pressedAgain = false, seenRunning = false;
            State state = State.Running;
            while (true)
            {
                await Task.Delay(PollMs, stop);
                var now = TestsOf(await Scrape()).FirstOrDefault(t => t.Name == first.Name);
                if (now == null) { state = State.NotRun; break; }
                state = now.State;
                double elapsed = (DateTime.UtcNow - start).TotalSeconds;
                seenRunning |= state == State.Running;
                // The button shows its last result until the press lands: a result counts once the test was seen
                // running, or when it never showed running within StartSeconds.
                if (state != State.Running && (seenRunning || elapsed > StartSeconds)) break;
                if (elapsed > GiveUpSeconds) break;
                if (state == State.Running && !pressedAgain && elapsed >= EndsByItselfSeconds && now.Enabled)
                {
                    pressedAgain = true;
                    await Press(now.Label);
                }
            }
            say(ResultLine(first.Name, state));
        }
        await Press(PathToPage[0]);
        return true;
    }
}
