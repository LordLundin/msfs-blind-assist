using MSFSBlindAssist.FirstOfficer.Models;

namespace MSFSBlindAssist.FirstOfficer.C680;

using Flow = FlowDefinition<C680FoStateEvaluator>;
using Group = ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>;

/// <summary>The Citation Sovereign+'s flows, one per phase of <see cref="C680FoProcedures"/>.</summary>
public static class C680FoFlowDefinitions
{
    public static List<Flow> Build(Func<bool> manageYawDamper) =>
        C680FoProcedures.Build(manageYawDamper).Select(p => p.ToFlow()).ToList();
}

/// <summary>
/// The Citation Sovereign+'s checklist groups in flying order: each phase's action group, then the aircraft's
/// own short checklist of the same title as its read-back (<see cref="C680FoReadback"/>). A checklist of the
/// aircraft's card with no phase follows at the end, in the card's order. With no pages (the package not found)
/// the action groups stand alone.
/// </summary>
public static class C680FoChecklistDefinitions
{
    public static List<Group> Build(Func<bool> manageYawDamper, IReadOnlyList<C680ChecklistPage>? pages)
    {
        var phases = C680FoProcedures.Build(manageYawDamper);
        var detects = new Dictionary<string, (string Field, Func<double, bool> Holds)>(StringComparer.Ordinal);
        foreach (var phase in phases)
            foreach (var kv in phase.Detects) detects[kv.Key] = kv.Value;

        var readback = pages == null ? new List<Group>() : C680FoReadback.Build(pages, detects);
        var placed = new HashSet<string>(StringComparer.Ordinal);
        var groups = new List<Group>();

        foreach (var phase in phases)
        {
            groups.Add(phase.ToGroup());
            var page = readback.FirstOrDefault(g => g.Id == C680FoReadback.ReadbackId(phase.Id));
            if (page != null && placed.Add(page.Id)) groups.Add(page);
        }

        foreach (var g in readback)
            if (placed.Add(g.Id)) groups.Add(g);

        return groups;
    }
}
