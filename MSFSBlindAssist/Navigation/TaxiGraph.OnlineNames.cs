using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Services.TaxiAugment;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// Taxiways the scenery still calls by an old name. Online data names pavement piece by piece, and a
/// controller uses the online name: at WSSS (2026-12-26) the scenery's SC2 is taxiway S and its EP is T.
/// A few pieces the scenery leaves unnamed take the online names S and T, so "via S, T" was looked for on
/// those pieces alone and "could not follow specified taxiways". Every piece whose online name is S now
/// counts as S when a clearance asks for it. The scenery's own names are never changed [AUG-5].
/// </summary>
public partial class TaxiGraph
{
    /// <summary>A run of pieces known by an online name alone counts from this length on: shorter is a
    /// piece of a crossing taxiway that happened to lie under the online line.</summary>
    private const double ONLINE_RUN_MIN_M = 100.0;

    // Online name -> nodes of the pieces that carry it only there, beside _taxiwayNodeIndex, which keeps
    // the stored names alone (the intersection list and the taxiway lists read that one).
    private readonly Dictionary<string, List<int>> _onlineNameNodes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gives edges and nodes the online names they are also known by. A name the scenery itself uses anywhere
    /// is never one: "via B" is the scenery's B, whatever else the online data calls B.
    /// </summary>
    private void ApplyOnlineNames(IReadOnlyList<(TaxiEdge Forward, TaxiEdge Reverse, List<string> Aliases)> aliased,
        IReadOnlySet<string> sceneryNames)
    {
        var byName = new Dictionary<string, (string Spelling, List<(TaxiEdge F, TaxiEdge R)> Pieces)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (forward, reverse, aliases) in aliased)
        {
            foreach (string alias in aliases)
            {
                string key = TaxiDataMerger.NormalizeTaxiwayName(alias);
                if (key.Length == 0 || sceneryNames.Contains(key)) continue;
                if (!byName.TryGetValue(key, out var entry))
                {
                    // The spelling of the pieces stored under this name, when there are any [RTE-25].
                    string spelling = _taxiwayNodeIndex.Keys.FirstOrDefault(
                        n => TaxiDataMerger.NormalizeTaxiwayName(n).Equals(key, StringComparison.OrdinalIgnoreCase)) ?? alias.Trim();
                    byName[key] = entry = (spelling, new List<(TaxiEdge, TaxiEdge)>());
                }
                entry.Pieces.Add((forward, reverse));
            }
        }

        foreach (var (spelling, pieces) in byName.Values)
        {
            foreach (var run in ConnectedRuns(pieces))
            {
                bool meetsStoredName = _taxiwayNodeIdSet.TryGetValue(spelling, out var stored)
                    && run.Any(p => stored.Contains(p.F.FromNodeId) || stored.Contains(p.F.ToNodeId));
                if (!meetsStoredName && run.Sum(p => p.F.DistanceMeters) < ONLINE_RUN_MIN_M) continue;
                foreach (var (forward, reverse) in run)
                {
                    forward.OnlineNames = forward.OnlineNames.Append(spelling).ToArray();
                    reverse.OnlineNames = reverse.OnlineNames.Append(spelling).ToArray();
                    AddOnlineNode(spelling, forward.FromNodeId);
                    AddOnlineNode(spelling, forward.ToNodeId);
                }
            }
        }
    }

    private void AddOnlineNode(string name, int nodeId)
    {
        if (!Nodes.TryGetValue(nodeId, out var node) || !node.OnlineTaxiwayNames.Add(name)) return;
        if (!_onlineNameNodes.TryGetValue(name, out var nodes)) _onlineNameNodes[name] = nodes = new List<int>();
        nodes.Add(nodeId);
    }

    private static List<List<(TaxiEdge F, TaxiEdge R)>> ConnectedRuns(List<(TaxiEdge F, TaxiEdge R)> pieces)
    {
        var atNode = new Dictionary<int, List<int>>();
        for (int i = 0; i < pieces.Count; i++)
            foreach (int id in new[] { pieces[i].F.FromNodeId, pieces[i].F.ToNodeId })
            {
                if (!atNode.TryGetValue(id, out var list)) atNode[id] = list = new List<int>();
                list.Add(i);
            }

        var runs = new List<List<(TaxiEdge, TaxiEdge)>>();
        var done = new bool[pieces.Count];
        for (int i = 0; i < pieces.Count; i++)
        {
            if (done[i]) continue;
            var run = new List<(TaxiEdge, TaxiEdge)>();
            var pending = new Stack<int>();
            pending.Push(i);
            done[i] = true;
            while (pending.Count > 0)
            {
                var piece = pieces[pending.Pop()];
                run.Add(piece);
                foreach (int id in new[] { piece.F.FromNodeId, piece.F.ToNodeId })
                    foreach (int next in atNode[id])
                        if (!done[next]) { done[next] = true; pending.Push(next); }
            }
            runs.Add(run);
        }
        return runs;
    }
}
