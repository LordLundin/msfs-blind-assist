using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// Carries a departure's entry path on to the runway when the route's own last node stops just beside it.
/// The route ends at the node nearest the lineup point, which need not be on the pavement: WSSS 02C by T13
/// (2026-12-26) ended 38 m from the centreline, 9 m short of the edge, with T13's next node on the
/// centreline. The entry path was then dropped, and the lineup tone cut from the hold line across the grass.
/// </summary>
public static class RunwayEntryExtension
{
    /// <summary>The furthest the taxi lines are followed past the route's end to reach the pavement.</summary>
    public const double MaxMetres = 150.0;

    /// <summary>A sharper turn than this at the route's end is a way back, not a way on.</summary>
    public const double MaxTurnDegrees = 110.0;

    /// <summary>
    /// The nodes to follow after the last of <paramref name="entryPath"/> (hold line first) to be on
    /// <paramref name="runway"/>'s pavement, nearest way first and along the same taxiway when it leads there;
    /// null when no taxi line does within <see cref="MaxMetres"/>.
    /// </summary>
    /// <param name="arrivalBearing">The direction the path arrives at its last node in, degrees true.</param>
    /// <param name="arrivalTaxiway">The taxiway it arrives on, or blank.</param>
    public static List<TaxiNode>? Find(TaxiGraph graph, IReadOnlyList<TaxiNode> entryPath, RunwayShape runway,
        double arrivalBearing, string? arrivalTaxiway)
    {
        // A path that goes out and comes back over itself is no way onto the runway to begin with, and carrying
        // it on would only keep the detour (EGKK 08L by J7: 821 m round the runway's end and back).
        if (entryPath.Count == 0 || entryPath.Select(n => n.NodeId).Distinct().Count() != entryPath.Count) return null;
        return (string.IsNullOrEmpty(arrivalTaxiway) ? null
                   : Search(graph, entryPath, runway, arrivalBearing, arrivalTaxiway))
               ?? Search(graph, entryPath, runway, arrivalBearing, null);
    }

    private static List<TaxiNode>? Search(TaxiGraph graph, IReadOnlyList<TaxiNode> entryPath, RunwayShape runway,
        double arrivalBearing, string? onlyTaxiway)
    {
        int start = entryPath[^1].NodeId;
        var walked = entryPath.Select(n => n.NodeId).ToHashSet();
        var distance = new Dictionary<int, double> { [start] = 0.0 };
        var previous = new Dictionary<int, int>();
        var queue = new PriorityQueue<int, double>();
        queue.Enqueue(start, 0.0);

        while (queue.TryDequeue(out int id, out double soFar))
        {
            if (soFar > distance[id]) continue;
            if (id != start && graph.Nodes.TryGetValue(id, out var here)
                && runway.Contains(here.Latitude, here.Longitude, 0.0))
            {
                var path = new List<TaxiNode>();
                for (int at = id; at != start; at = previous[at]) path.Insert(0, graph.Nodes[at]);
                return path;
            }
            if (!graph.Adjacency.TryGetValue(id, out var edges)) continue;
            foreach (var edge in edges)
            {
                if (TaxiGraph.IsStandBridge(edge) || TaxiGraph.IsParkingLeadIn(edge)) continue;
                if (onlyTaxiway != null && !edge.IsOn(onlyTaxiway)) continue;
                if (walked.Contains(edge.ToNodeId) || !graph.Nodes.ContainsKey(edge.ToNodeId)) continue;
                if (id == start && Math.Abs(TaxiGraph.NormalizeAngle(edge.BearingDegrees - arrivalBearing)) > MaxTurnDegrees) continue;
                double next = soFar + edge.DistanceMeters;
                if (next > MaxMetres || (distance.TryGetValue(edge.ToNodeId, out double known) && known <= next)) continue;
                distance[edge.ToNodeId] = next;
                previous[edge.ToNodeId] = id;
                queue.Enqueue(edge.ToNodeId, next);
            }
        }
        return null;
    }
}
