using System.Globalization;
using System.Text;
using MSFSBlindAssist.FirstOfficer.Models;

namespace MSFSBlindAssist.FirstOfficer.C680;

using Item = ChecklistItem<C680FoActionExecutor, C680FoStateEvaluator>;
using Group = ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>;

/// <summary>
/// The Citation Sovereign+'s read-back checklists: the aircraft's OWN short normal checklists, read from the
/// installed package (<see cref="C680ChecklistFile"/>), in the vendor's words and order, dividers and tables
/// included. Nothing is transcribed.
///
/// Every checklist becomes a <c>*_CL</c> group named from its own title (<see cref="GroupId"/>), so a phase finds
/// its read-back by id and a checklist the vendor adds appears without a code change. No line carries an action
/// (FO-3). A line a flow step delivers is found by its checklist and its own words (<see cref="LineId"/>): it
/// auto-detects where the step reads a state, and is otherwise ticked by the step; every other line is a Captain
/// line, which the pilot ticks. A vendor edit that renames a line only loses that line's link: it reads as a
/// Captain line, never as a wrong tick.
/// </summary>
internal static class C680FoReadback
{
    /// <summary>A checklist title as a group id: "BEFORE ENGINE START" is BEFORE_ENGINE_START.</summary>
    public static string GroupId(string title)
    {
        var sb = new StringBuilder();
        foreach (char c in title.Trim().ToUpperInvariant())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '_') sb.Append('_');
        }
        return sb.ToString().TrimEnd('_');
    }

    /// <summary>The read-back group of a phase.</summary>
    public static string ReadbackId(string phaseId) => phaseId + "_CL";

    /// <summary>
    /// A read-back line's id: its checklist and its own words, so a flow step names the line it delivers by what
    /// the aircraft calls it. <paramref name="occurrence"/> tells apart a subject a checklist has twice (Parking's
    /// two parking brake lines).
    /// </summary>
    public static string LineId(string phaseId, string action, int occurrence = 1)
        => $"{ReadbackId(phaseId)}:{GroupId(action)}" + (occurrence > 1 ? ":" + occurrence.ToString(CultureInfo.InvariantCulture) : "");

    /// <summary>"Before Engine Start Checklist", from the vendor's capitals.</summary>
    public static string GroupName(string title)
        => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(title.Trim().ToLowerInvariant()) + " Checklist";

    /// <summary>The read-back groups of the pages, each line detecting on <paramref name="detects"/> where a flow
    /// step registered its state.</summary>
    public static List<Group> Build(IReadOnlyList<C680ChecklistPage> pages,
        IReadOnlyDictionary<string, (string Field, Func<double, bool> Holds)> detects)
    {
        var groups = new List<Group>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in pages)
        {
            string phaseId = GroupId(page.Title);
            string groupId = ReadbackId(phaseId);
            if (phaseId.Length == 0 || !used.Add(groupId)) continue;   // a second checklist of the same title is not a second group

            var items = new List<Item>();
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            int note = 0;
            foreach (var line in page.Lines)
            {
                if (!line.IsItem)
                {
                    if (string.IsNullOrWhiteSpace(line.Text)) continue;
                    items.Add(new Item
                    {
                        Id = $"{groupId}:NOTE:{(++note).ToString(CultureInfo.InvariantCulture)}", GroupId = groupId,
                        Label = line.Text!, Type = ChecklistItemType.Informational, ManualCompletionAllowed = false,
                    });
                    continue;
                }

                string subject = GroupId(line.Action!);
                int occurrence = seen[subject] = seen.GetValueOrDefault(subject) + 1;
                string id = LineId(phaseId, line.Action!, occurrence);
                string label = string.IsNullOrWhiteSpace(line.State) ? line.Action! : $"{line.Action}: {line.State}";
                items.Add(detects.TryGetValue(id, out var detect)
                    ? new Item
                    {
                        Id = id, GroupId = groupId, Label = label,
                        Type = ChecklistItemType.AutoDetectable,
                        AutoCompleteAllowed = true, ManualCompletionAllowed = true,
                        StateFieldName = detect.Field, StateCondition = detect.Holds,
                        RevertBehavior = RevertBehavior.RevertToState,
                    }
                    : new Item
                    {
                        Id = id, GroupId = groupId, Label = label,
                        Type = ChecklistItemType.CaptainReminder, ManualCompletionAllowed = true,
                    });
            }
            groups.Add(new Group { Id = groupId, Name = GroupName(page.Title), Items = items });
        }
        return groups;
    }
}
