using System.Collections.Generic;
using System.Linq;
using MSFSBlindAssist.FirstOfficer.C680;
using MSFSBlindAssist.FirstOfficer.Models;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>The aircraft's checklist file as the First Officer reads it, and the read-back built from it.</summary>
public class C680FoReadbackTests
{
    private const string Json = """
        {
          "normal_short": [
            { "title": "BEFORE ENGINE START", "items": [
                { "action": "PARK BRAKE", "state": "SET" },
                { "type": "divider", "text": "- WHEN CLEARED -" },
                { "action": "PARK BRAKE", "state": "RELEASED" },
                { "action": "EICAS" },
                { "type": "table", "header": "SPEEDS", "columns": ["WEIGHT", "20.000", "21.000"], "rows": [["VREF", "94", "97"]] }
            ] },
            { "title": "No items here" },
            { "title": "Before Engine Start", "items": [ { "action": "SECOND COPY", "state": "IGNORED" } ] }
          ],
          "normal": [ { "title": "Other list", "items": [ { "action": "X", "state": "Y" } ] } ]
        }
        """;

    [Fact]
    public void The_reader_takes_one_list_with_its_items_dividers_and_tables_in_order()
    {
        var pages = C680ChecklistFile.Read(Json, C680ChecklistFile.ShortNormalList);
        Assert.Equal(new[] { "BEFORE ENGINE START", "Before Engine Start" }, pages.Select(p => p.Title));
        var lines = pages[0].Lines;
        Assert.Equal(new[] { "PARK BRAKE", null, "PARK BRAKE", "EICAS", null, null, null }, lines.Select(l => l.Action));
        Assert.Equal("- WHEN CLEARED -", lines[1].Text);
        Assert.Null(lines[3].State);
        Assert.Equal(new[] { "SPEEDS", "WEIGHT: 20.000, 21.000", "VREF: 94, 97" }, lines.Skip(4).Select(l => l.Text));
    }

    [Fact]
    public void A_list_the_file_does_not_have_reads_as_empty()
        => Assert.Empty(C680ChecklistFile.Read(Json, "abnormal_short"));

    [Fact]
    public void A_title_becomes_the_group_id_and_name_and_a_line_is_named_by_its_own_words()
    {
        Assert.Equal("BEFORE_ENGINE_START", C680FoReadback.GroupId(" Before Engine Start "));
        Assert.Equal("GND_RECOG_NAV_LIGHTS", C680FoReadback.GroupId("GND RECOG&NAV LIGHTS"));
        Assert.Equal("BATT_BUTTON_BOTH", C680FoReadback.GroupId("BATT BUTTON(BOTH)"));
        Assert.Equal("Before Engine Start Checklist", C680FoReadback.GroupName("BEFORE ENGINE START"));
        Assert.Equal("PARKING_CL:PARKING_BRAKE", C680FoReadback.LineId("PARKING", "PARKING BRAKE"));
        Assert.Equal("PARKING_CL:PARKING_BRAKE:2", C680FoReadback.LineId("PARKING", "PARKING BRAKE", 2));
    }

    [Fact]
    public void A_linked_line_detects_its_state_the_others_are_captain_lines_and_text_is_never_ticked()
    {
        var pages = C680ChecklistFile.Read(Json, C680ChecklistFile.ShortNormalList);
        var detects = new Dictionary<string, (string, System.Func<double, bool>)>
        {
            ["BEFORE_ENGINE_START_CL:PARK_BRAKE"] = ("C680_PARK_BRAKE", v => v > 0.5),
        };
        var group = Assert.Single(C680FoReadback.Build(pages, detects));   // the second checklist of the same title is not a second group
        Assert.Equal("BEFORE_ENGINE_START_CL", group.Id);

        var set = group.Items[0];
        Assert.Equal("PARK BRAKE: SET", set.Label);
        Assert.Equal(ChecklistItemType.AutoDetectable, set.Type);
        Assert.Equal("C680_PARK_BRAKE", set.StateFieldName);
        Assert.Null(set.CheckAction);

        Assert.Equal(ChecklistItemType.Informational, group.Items[1].Type);
        Assert.False(group.Items[1].ManualCompletionAllowed);

        var released = group.Items[2];
        Assert.Equal("BEFORE_ENGINE_START_CL:PARK_BRAKE:2", released.Id);
        Assert.Equal(ChecklistItemType.CaptainReminder, released.Type);

        Assert.Equal("EICAS", group.Items[3].Label);   // a line with no state keeps its words alone
        Assert.Equal(7, group.Items.Count);
        Assert.Equal(group.Items.Count, group.Items.Select(i => i.Id).Distinct().Count());
    }
}
