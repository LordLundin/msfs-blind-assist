using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.C680;
using MSFSBlindAssist.FirstOfficer.Models;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// The First Officer's tests (FOC-9): each one row that says passed or failed, worded from what the aircraft shows; the
/// touchscreen's System Tests read off the page; the vendor's limits read from its own checklist file.
/// </summary>
public class C680FoTestsTests
{
    private sealed class FakeHost : IC680TestHost
    {
        public readonly Dictionary<string, double> Values = new();
        public readonly List<(string Key, int Value)> Writes = new();
        public readonly List<string> Said = new();
        public Action<string, int>? OnWrite;
        public IReadOnlyList<string>? Cas { get; set; } = Array.Empty<string>();
        public IReadOnlyList<C680ChecklistPage>? NormalChecklists { get; set; }
        public Task<bool> WriteAsync(string key, int value) { Writes.Add((key, value)); OnWrite?.Invoke(key, value); return Task.FromResult(true); }
        public double Read(string field) => Values.TryGetValue(field, out var v) ? v : double.NaN;
        public void Refresh(IEnumerable<string> keys) { }
        public void Say(string text) => Said.Add(text);
        public Task<bool> RunTouchscreenTestsAsync(CancellationToken stop) => Task.FromResult(false);
    }

    [Fact]
    public void Every_test_is_one_flow_row_with_its_own_action_line()
    {
        var phases = C680FoTestData.Phases();
        var testSteps = phases.SelectMany(p => p.Steps).Where(s => s.EventName != null && C680FoTests.Handles(s.EventName)).ToList();
        Assert.Equal(C680FoTests.Keys.OrderBy(k => k), testSteps.Select(s => s.EventName!).OrderBy(k => k));
        foreach (var step in testSteps)
        {
            Assert.Equal(FlowStepActionType.SetSwitch, step.ActionType);
            Assert.Equal(FlowStepFailurePolicy.Skip, step.FailurePolicy);   // a failure speaks and the flow goes on
            Assert.Equal(step.Id, step.CompletesChecklistItemId);
        }
    }

    [Fact]
    public void The_autopilot_test_is_the_first_officers_and_the_warning_systems_line_is_gone()
    {
        var steps = C680FoTestData.Phases().SelectMany(p => p.Steps).ToList();
        Assert.Equal(C680FoTests.Autopilot, steps.Single(s => s.Id == "AS_AP_TEST").EventName);
        Assert.DoesNotContain(steps, s => s.Id == "PR_WARNING");
    }

    [Fact]
    public async Task The_standby_power_test_passes_on_the_green_light()
    {
        var host = new FakeHost();
        host.OnWrite = (k, v) => { if (k == "C680_STBY_PWR" && v == C680FoProcedures.StandbyTest) host.Values["C680_STBY_LED_G"] = 1; };
        Assert.True(await C680FoTests.RunAsync(C680FoTests.StandbyPower, host, CancellationToken.None));
        Assert.Equal(new[] { ("C680_STBY_PWR", C680FoProcedures.StandbyTest) }, host.Writes);
        Assert.Equal(new[] { "Standby power test: passed." }, host.Said);
    }

    [Theory]
    [InlineData(true, true, "APU fire test: passed.")]
    [InlineData(false, false, "APU fire test: failed: the fire light did not light.")]
    [InlineData(true, false, "APU fire test: failed: the fire light stayed lit.")]
    public void The_apu_fire_test_wants_the_light_on_then_out(bool lit, bool outAfter, string said)
        => Assert.Equal(said, C680FoTests.ApuFireResult(lit, outAfter));

    [Theory]
    [InlineData(true, true, 1.0, "Autopilot test: passed.")]
    [InlineData(true, true, 0.0, "Autopilot test: failed: AP FAIL shown.")]
    [InlineData(false, false, 1.0, "Autopilot test: failed: the autopilot did not engage.")]
    [InlineData(true, false, 1.0, "Autopilot test: failed: the yoke disconnect did not disengage it.")]
    public void The_autopilot_test_reads_its_own_self_test_on_the_cas(bool engaged, bool off, double clear, string said)
        => Assert.Equal(said, C680FoTests.AutopilotResult(engaged, off, clear));

    [Fact]
    public async Task The_autopilot_test_engages_disconnects_and_puts_the_flight_directors_back()
    {
        var host = new FakeHost();
        host.Values["C680_AP_FD_L"] = 0; host.Values["C680_AP_FD_R"] = 1;
        host.OnWrite = (k, v) =>
        {
            if (k == "C680_AP_MASTER") { host.Values["C680_AP_MASTER"] = 1; host.Values["C680_AP_FD_L"] = 1; }
            if (k == "C680_AP_DISC") host.Values["C680_AP_MASTER"] = 0;
        };
        Assert.True(await C680FoTests.RunAsync(C680FoTests.Autopilot, host, CancellationToken.None));
        Assert.Equal(new[] { ("C680_AP_MASTER", 1), ("C680_AP_DISC", 1), ("C680_AP_FD_L", 0) }, host.Writes);
        Assert.Equal(new[] { "Autopilot test: passed." }, host.Said);
    }

    [Fact]
    public async Task The_pitot_check_is_skipped_while_the_cas_is_unread()
    {
        var host = new FakeHost { Cas = null };
        Assert.False(await C680FoTests.RunAsync(C680FoTests.PitotHeat, host, CancellationToken.None));
        Assert.Empty(host.Said);
    }

    // ---- the vendor's own limits, from its checklist file's shape ----

    private const string Normal = """
        { "normal": [ { "title": "Cockpit/Cabin Inspection", "items": [
            { "action": "Hydraulic Quantity", "state": "Check 120 to 700 cu in" },
            { "action": "Oxygen Pressure", "state": "Check Per Table" },
            { "type": "table", "columns": ["TEMP (°F)", "-40", "0", "70", "100", "120"], "rows": [["PRESS (PSI)", "1290", "1475", "1800", "1940", "2075"]] },
            { "action": "Next", "state": "Item" } ] } ] }
        """;

    [Fact]
    public void The_limits_are_read_from_the_vendors_checklist()
    {
        var pages = C680ChecklistFile.Read(Normal, C680ChecklistFile.NormalList);
        Assert.Equal((120.0, 700.0), C680VendorLimits.HydraulicQuantity(pages));
        Assert.Equal(1800, C680VendorLimits.OxygenFullPsi(pages, 70));
        Assert.Equal(1870, C680VendorLimits.OxygenFullPsi(pages, 85));
        Assert.Equal(2075, C680VendorLimits.OxygenFullPsi(pages, 140));   // held at the table's end
        Assert.Null(C680VendorLimits.HydraulicQuantity(null));
    }

    [Theory]
    [InlineData(100, "Hydraulic quantity: failed: 100 cubic inches, below 120.")]
    [InlineData(302, "Hydraulic quantity: passed, 302 cubic inches.")]
    public void Hydraulic_quantity_is_checked_against_the_vendors_range(double qty, string said)
        => Assert.Equal(said, C680FoTests.HydraulicsResult(qty, (120, 700)));

    // ---- the touchscreen System Tests page ----

    [Fact]
    public void The_page_lists_its_test_buttons_by_their_state_words()
    {
        var tests = C680SystemTests.TestsOf(new[]
        {
            "Page: System Tests", "Status Ready To Execute", "[Auto Test, off]",
            "[Stall Warn blank]", "[Engine Fire Done]", "[Traffic In Progress] (disabled)", "[HF1 Fail]",
        });
        Assert.Equal(new[] { "Stall Warn", "Engine Fire", "Traffic", "HF1" }, tests.Select(t => t.Name));
        Assert.Equal(new[] { C680SystemTests.State.NotRun, C680SystemTests.State.Passed, C680SystemTests.State.Running, C680SystemTests.State.Failed },
            tests.Select(t => t.State));
        Assert.False(tests[2].Enabled);
    }

    [Fact]
    public async Task The_runner_opens_the_page_runs_each_test_and_says_its_result()
    {
        // A page that answers: Home and the way there, then two tests, one that ends by itself.
        string title = "Home";
        var tests = new Dictionary<string, string> { ["Stall Warn"] = "blank", ["Overspeed"] = "blank" };
        int polls = 0;
        Task<string> Invoke(string expr)
        {
            if (expr.Contains("scrape"))
            {
                var rows = new List<string> { "Page: " + title };
                if (title == C680SystemTests.PageTitle)
                {
                    polls++;
                    foreach (var k in tests.Keys.ToList())
                        if (tests[k] == "In Progress" && polls > 2) tests[k] = k == "Overspeed" ? "Fail" : "Done";
                    rows.AddRange(tests.Select(t => $"[{t.Key} {t.Value}]"));
                }
                return Task.FromResult(System.Text.Json.JsonSerializer.Serialize(new { ok = true, rows }));
            }
            string label = System.Text.Json.JsonSerializer.Deserialize<string>(expr[(expr.IndexOf('(') + 1)..expr.LastIndexOf(')')])!;
            if (C680SystemTests.PathToPage.Contains(label)) { title = label == "Home" ? "Home" : label; return Task.FromResult("ok"); }
            var test = tests.Keys.FirstOrDefault(k => label.StartsWith(k + " ", StringComparison.Ordinal));
            if (test != null) { tests[test] = "In Progress"; polls = 0; return Task.FromResult("ok"); }
            return Task.FromResult("none");
        }
        var said = new List<string>();
        Assert.True(await C680SystemTests.RunAsync(Invoke, said.Add, CancellationToken.None));
        Assert.Equal(new[] { "Stall Warn test: passed.", "Overspeed test: failed." }, said);
        Assert.Equal("Home", title);   // left on Home
    }

    [Fact]
    public async Task An_unpowered_touchscreen_runs_nothing()
    {
        var said = new List<string>();
        Assert.False(await C680SystemTests.RunAsync(_ => Task.FromResult("{\"ok\":true,\"rows\":[\"Screen: off\"]}"), said.Add, CancellationToken.None));
        Assert.Empty(said);
    }
}
