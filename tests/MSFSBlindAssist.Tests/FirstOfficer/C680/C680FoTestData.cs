using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using MSFSBlindAssist.FirstOfficer.C680;
using MSFSBlindAssist.FirstOfficer.Models;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// Stand-in for the aircraft's checklist file, which CI does not have: one checklist per phase, under the
/// phase's own title, holding the lines the flow steps link (built from the links themselves) plus a divider
/// and a table in the file's shape. The tests that need the vendor's real words read the installed package
/// when one is there (<see cref="C680FoStructureTests"/>).
/// </summary>
internal static class C680FoTestData
{
    public static List<C680FoPhase> Phases(bool manageYawDamper = true) => C680FoProcedures.Build(() => manageYawDamper);

    /// <summary>A checklist title that <see cref="C680FoReadback.GroupId"/> turns back into the phase id.</summary>
    public static string TitleOf(string phaseId) => phaseId.Replace('_', ' ');

    public static string StandInJson()
    {
        var checklists = Phases().Select(phase => new
        {
            title = TitleOf(phase.Id),
            items = phase.Steps.SelectMany(s => s.AlsoCompletesChecklistItemIds).Distinct()
                .Select(id => (object)new { action = ActionOf(id), state = "SET" })
                .Append(new { type = "divider", text = "-WHEN PASSING 10'000'-" })
                .Append(new { type = "table", header = "SPEEDS", columns = new[] { "WEIGHT", "20.000", "21.000" }, rows = new[] { new[] { "VREF", "94", "97" } } })
                .ToArray(),
        });
        return JsonSerializer.Serialize(new Dictionary<string, object> { [C680ChecklistFile.ShortNormalList] = checklists });
    }

    // "PARKING_CL:PARKING_BRAKE:2" → "PARKING BRAKE": a second occurrence is the same subject listed again.
    private static string ActionOf(string lineId) => lineId.Split(':')[1].Replace('_', ' ');

    public static IReadOnlyList<C680ChecklistPage> StandInPages()
        => C680ChecklistFile.Read(StandInJson(), C680ChecklistFile.ShortNormalList);

    public static List<ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>> StandInGroups()
        => C680FoChecklistDefinitions.Build(() => true, StandInPages());
}
