using System.Windows.Forms;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Dev;
using Xunit;

namespace MSFSBlindAssist.Tests;

public class DevSpeechLogTests
{
    [Theory]
    [InlineData(0x00DD0000, 1000, 1250, "] (waited 250 ms)")]
    [InlineData(0x00470004, 1000, 990, "Shift+G (waited 0 ms)")]
    [InlineData(0x00590006, int.MaxValue - 9, int.MinValue + 10, "Ctrl+Shift+Y (waited 20 ms)")]   // the tick clock wraps
    public void A_hotkey_is_recorded_by_name_with_how_long_it_waited(long lParam, int pressed, int now, string expected)
        => Assert.Equal(expected, MSFSBlindAssist.Accessibility.DevSpeechTap.KeyText(lParam, pressed, now));

    private static readonly DateTime T = new(2026, 10, 6, 14, 3, 7, 250);

    [Fact]
    public void A_cursor_returns_only_newer_lines_and_the_next_cursor()
    {
        var log = new DevSpeechLog();
        log.Add(SpeechKind.Interrupt, "Heading 270", T);
        log.Add(SpeechKind.Queued, "Gear down", T);

        string all = log.Render(0, out long next);
        Assert.Equal("0 14:03:07.250 INTERRUPT: Heading 270\n1 14:03:07.250 queue: Gear down\n", all);
        Assert.Equal(2, next);

        log.Add(SpeechKind.Polite, "Gear down", T);
        Assert.Equal("2 14:03:07.250 say: Gear down\n", log.Render(next, out next));
        Assert.Equal(3, next);
        Assert.Equal("", log.Render(next, out _));
    }

    [Fact]
    public void Evicted_lines_are_reported_never_skipped_silently()
    {
        var log = new DevSpeechLog(capacity: 2);
        for (int i = 0; i < 5; i++) log.Add(SpeechKind.Polite, "line " + i, T);

        string text = log.Render(1, out long next);
        Assert.StartsWith("# 2 older line(s) evicted\n3 ", text);
        Assert.Contains("line 4", text);
        Assert.Equal(5, next);
    }

    [Fact]
    public void The_ring_keeps_the_newest_lines_in_order_across_many_wraps()
    {
        var log = new DevSpeechLog(capacity: 3);
        for (int i = 0; i < 11; i++) log.Add(SpeechKind.Polite, "line " + i, T);

        Assert.Equal("8 14:03:07.250 say: line 8\n9 14:03:07.250 say: line 9\n10 14:03:07.250 say: line 10\n", log.Render(8, out long next));
        Assert.Equal(11, next);
        Assert.StartsWith("# 8 older line(s) evicted\n8 ", log.Render(0, out _));
    }

    [Fact]
    public void A_long_flight_fits_without_eviction()
    {
        // 2026-12-23: a 2-hour flight spoke about 2,400 lines and the 1,000-line buffer lost 1,440.
        var log = new DevSpeechLog();
        for (int i = 0; i < 20000; i++) log.Add(SpeechKind.Polite, "x", T);
        Assert.StartsWith("0 ", log.Render(0, out long next));
        Assert.Equal(20000, next);
    }

    [Fact]
    public void Every_line_reaches_the_sink_evicted_or_not_and_a_failing_sink_loses_nothing()
    {
        var file = new List<string>();
        var log = new DevSpeechLog(capacity: 2, sink: file.Add);
        log.Add(SpeechKind.Interrupt, "Heading 270", T);
        log.Add(SpeechKind.Suppressed, "a\r\nb", T);
        log.Add(SpeechKind.Polite, "", T);
        log.Add(SpeechKind.Queued, "Gear down", T);
        Assert.Equal(new[] { "0 INTERRUPT: Heading 270", "1 suppressed: a  b", "2 queue: Gear down" }, file);

        var broken = new DevSpeechLog(sink: _ => throw new IOException("disk full"));
        broken.Add(SpeechKind.Polite, "still here", T);
        Assert.Contains("still here", broken.Render(0, out _));
    }

    [Fact]
    public void Empty_text_is_not_recorded_and_newlines_are_flattened()
    {
        var log = new DevSpeechLog();
        log.Add(SpeechKind.Polite, "", T);
        log.Add(SpeechKind.Polite, "a\r\nb", T);
        Assert.Equal("0 14:03:07.250 say: a  b\n", log.Render(0, out long next));
        Assert.Equal(1, next);
    }
}

public class DevWebTests
{
    [Fact]
    public void A_masked_box_says_how_much_it_holds_and_anything_else_says_nothing()
    {
        Assert.Equal("", DevWeb.MaskedNote(null));
        Assert.Equal(", masked: holds 0 characters", DevWeb.MaskedNote(0));
        Assert.Equal(", masked: holds 1 character", DevWeb.MaskedNote(1));
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try { Assert.Equal(", masked: holds 1234 characters", DevWeb.MaskedNote(1234)); }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }
}

public class DevRequestTests
{
    [Fact]
    public void Parses_path_query_and_headers()
    {
        var r = DevRequest.ParseHead("POST /ui/?form=Taxi%20Assist&do=select&value=Gate+A9&items HTTP/1.1\r\nHost: 127.0.0.1:8790\r\nX-Dev-Token: abc\r\nContent-Length: 4");
        Assert.NotNull(r);
        Assert.Equal("POST", r!.Method);
        Assert.Equal("/ui", r.Path);
        Assert.Equal("Taxi Assist", r.Q("form"));
        Assert.Equal("Gate A9", r.Q("value"));
        Assert.True(r.Flag("items"));
        Assert.False(r.Flag("hidden"));
        Assert.Equal("abc", r.Headers["x-dev-token"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("GET")]
    [InlineData("GET nopath HTTP/1.1")]
    public void Rejects_a_malformed_request_line(string head) => Assert.Null(DevRequest.ParseHead(head));

    [Fact]
    public void Root_path_stays_root() => Assert.Equal("/", DevRequest.ParseHead("GET / HTTP/1.1")!.Path);
}

public class DevAccessTests
{
    private static DevRequest Req(params string[] headers) =>
        DevRequest.ParseHead("GET /state HTTP/1.1\r\n" + string.Join("\r\n", headers))!;

    [Fact]
    public void The_right_token_from_loopback_passes() =>
        Assert.Null(DevAccess.Check(Req("Host: 127.0.0.1:8790", "X-Dev-Token: secret"), "secret", tokenRequired: true));

    [Fact]
    public void A_missing_or_wrong_token_is_refused()
    {
        Assert.Equal(401, DevAccess.Check(Req("Host: localhost:8790"), "secret", true)!.Value.Status);
        Assert.Equal(401, DevAccess.Check(Req("Host: localhost:8790", "X-Dev-Token: guess"), "secret", true)!.Value.Status);
    }

    [Fact]
    public void Health_needs_no_token() =>
        Assert.Null(DevAccess.Check(Req("Host: 127.0.0.1"), "secret", tokenRequired: false));

    [Fact]
    public void A_browser_page_is_refused_even_with_the_token() =>
        Assert.Equal(403, DevAccess.Check(Req("Host: 127.0.0.1:8790", "Origin: https://example.com", "X-Dev-Token: secret"), "secret", true)!.Value.Status);

    [Theory]
    [InlineData("evil.example:8790")]
    [InlineData("127.0.0.1.evil.example")]
    public void A_rebound_host_name_is_refused(string host) =>
        Assert.Equal(403, DevAccess.Check(Req("Host: " + host, "X-Dev-Token: secret"), "secret", true)!.Value.Status);

    [Fact]
    public void An_ipv6_loopback_host_passes() =>
        Assert.Null(DevAccess.Check(Req("Host: [::1]:8790", "X-Dev-Token: secret"), "secret", true));
}

public class DevFormInspectorTests
{
    private const int VK_CONTROL = 0x11, VK_LCONTROL = 0xA2, VK_SHIFT = 0x10, VK_LSHIFT = 0xA0, VK_CAPITAL = 0x14;

    [Fact]
    public void A_stale_ctrl_is_cleared_and_its_toggle_bit_kept()
    {
        var state = new byte[256];
        state[VK_CONTROL] = 0x81;     // down + toggled
        state[VK_LCONTROL] = 0x80;
        state[VK_CAPITAL] = 0x81;     // not a modifier: left alone

        var cleared = DevFormInspector.ClearStaleModifiers(state, _ => false);

        Assert.Equal(new[] { VK_CONTROL, VK_LCONTROL }, cleared);
        Assert.Equal(0x01, state[VK_CONTROL]);
        Assert.Equal(0x00, state[VK_LCONTROL]);
        Assert.Equal(0x81, state[VK_CAPITAL]);
        Assert.Equal("Ctrl", DevFormInspector.ModifierNames(cleared));
    }

    [Fact]
    public void A_modifier_held_on_the_real_keyboard_is_kept()
    {
        var state = new byte[256];
        state[VK_SHIFT] = 0x80;
        state[VK_LSHIFT] = 0x80;
        state[VK_CONTROL] = 0x80;

        var cleared = DevFormInspector.ClearStaleModifiers(state, vk => vk is VK_SHIFT or VK_LSHIFT);

        Assert.Equal(new[] { VK_CONTROL }, cleared);
        Assert.Equal(0x80, state[VK_SHIFT]);
        Assert.Equal(0x00, state[VK_CONTROL]);
    }

    [Fact]
    public void Modifier_names_are_distinct_and_in_a_fixed_order() =>
        Assert.Equal("Ctrl+Shift+Win", DevFormInspector.ModifierNames(new[] { 0x5B, 0xA1, 0x10, 0xA3, 0x11 }));

    [Fact]
    public void A_virtual_list_view_is_read_by_index_and_capped()
    {
        using var lv = new ListView { VirtualMode = true, View = View.Details, VirtualListSize = 5 };
        lv.RetrieveVirtualItem += (_, e) =>
        {
            if (e.ItemIndex == 2) throw new InvalidOperationException("no row");
            e.Item = new ListViewItem(new[] { "Row " + e.ItemIndex, "detail" });
        };

        var rows = DevFormInspector.ListViewRows(lv, max: 4);

        Assert.Equal(4, rows.Count);
        Assert.Equal("Row 0 | detail", rows[0]);
        Assert.StartsWith("(unreadable: InvalidOperationException: no row", rows[2]);
        Assert.Equal("Row 3 | detail", rows[3]);
        // The describe path that used to throw on a virtual list.
        string described = DevFormInspector.DescribeOne(lv, withItems: true);
        Assert.Contains("5 item(s) (virtual)", described);
        Assert.Contains("[4] Row 4 | detail", described);
    }

    [Fact]
    public void An_ordinary_list_view_reads_the_same_way()
    {
        using var lv = new ListView();
        lv.Items.Add(new ListViewItem(new[] { "KJFK", "Kennedy" }));
        Assert.Equal(new[] { "KJFK | Kennedy" }, DevFormInspector.ListViewRows(lv, 10));
    }
}

/// <summary>The developer server's variable routes: parsing and wording, under a comma-decimal culture too.</summary>
public class DevVarTextTests
{
    private static T UnderCulture<T>(string name, Func<T> f)
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(name);
        try { return f(); }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }

    [Theory]
    [InlineData("A32NX_FOO", "L:A32NX_FOO")]
    [InlineData("L:A32NX_FOO", "L:A32NX_FOO")]
    [InlineData("l:A32NX_FOO", "L:A32NX_FOO")]
    [InlineData(" L:1:A32NX_FOO ", "L:1:A32NX_FOO")]
    [InlineData("B787_IRS_Knob_State:1", "L:B787_IRS_Knob_State:1")]
    [InlineData("A:PLANE ALTITUDE", "A:PLANE ALTITUDE")]
    [InlineData("a:PLANE ALTITUDE", "A:PLANE ALTITUDE")]
    public void An_lvar_name_gets_one_L_prefix(string given, string expected) =>
        Assert.Equal(expected, DevVarText.LVarName(given));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("L:")]
    public void An_empty_name_is_refused(string? given) => Assert.Null(DevVarText.LVarName(given));

    [Fact]
    public void The_calculator_write_is_invariant_and_fixed_point_under_a_comma_culture()
    {
        Assert.Equal("0.5 (>L:X, percent over 100)", UnderCulture("sv-SE", () => DevVarText.CalcWrite("L:X", 0.5, "percent over 100")));
        Assert.Equal("0.00001 (>L:X, number)", UnderCulture("de-DE", () => DevVarText.CalcWrite("L:X", 1e-5, "number")));
        Assert.Equal("-1013.25 (>L:1:X, millibars)", DevVarText.CalcWrite("L:1:X", -1013.25, "millibars"));
    }

    [Fact]
    public void Values_print_and_parse_invariant_under_a_comma_culture()
    {
        Assert.Equal("29.92", UnderCulture("sv-SE", () => DevVarText.Number(29.92)));
        Assert.Equal("(no value)", DevVarText.Number(null));
        Assert.True(UnderCulture("de-DE", () => DevVarText.TryValue("29.92", out double v) && v == 29.92));
        Assert.False(DevVarText.TryValue(null, out _));
    }

    [Theory]
    [InlineData(null, DevVarText.DefaultWaitMs)]
    [InlineData("junk", DevVarText.DefaultWaitMs)]
    [InlineData("500", 500)]
    [InlineData("-5", 0)]
    [InlineData("999999", DevVarText.MaxWaitMs)]
    public void Wait_defaults_and_clamps(string? q, int expected) => Assert.Equal(expected, DevVarText.Wait(q));

    [Theory]
    [InlineData(null, "Calc", true)]
    [InlineData("calc", "Calc", true)]
    [InlineData("DEF", "DataDef", true)]
    [InlineData("app", "App", true)]
    [InlineData("mcp", "Calc", false)]
    public void Via_names_the_write_path(string? via, string expected, bool ok)
    {
        Assert.Equal(ok, DevVarText.TryVia(via, out var w));
        Assert.Equal(expected, w.ToString());
    }

    [Fact]
    public void The_refresh_line_says_plainly_when_no_answer_came()
    {
        Assert.Equal("  refresh: fresh value 1.5 after 40 ms", UnderCulture("sv-SE", () => DevVarText.RefreshLine(1.5, 40, 2000)));
        Assert.Contains("NO answer within 2000 ms", DevVarText.RefreshLine(null, 2001, 2000));
        Assert.Contains("old cached", DevVarText.RefreshLine(null, 2001, 2000));
    }
}
