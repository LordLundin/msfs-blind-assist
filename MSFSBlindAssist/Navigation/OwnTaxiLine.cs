using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// The taxi line the aircraft is standing on, as a place to start a route from. Route starts are graph
/// NODES, and on a long straight line both of its ends can be further away than a node of a parallel
/// taxiway: WSSS 2026-12-26, on W (one 372 m edge, its ends 107 m behind and 266 m ahead) with U2 98 m to
/// the side, the route started on U2 and the tone led across the ground between them.
/// </summary>
public static class OwnTaxiLine
{
    /// <summary>A picked start this close stays, whatever line it is on.</summary>
    public const double KeepPickedWithinMetres = 60.0;

    /// <summary>
    /// The two ends of the nearest taxi line whose pavement holds the position, in the component asked for;
    /// null on runway pavement, on a stand's lead-in or off every line.
    /// </summary>
    public static (TaxiNode A, TaxiNode B)? Find(TaxiGraph graph, double lat, double lon, int? requiredComponentId)
    {
        if (RunwayPavement.IsOnPavement(lat, lon, graph.RunwayCenterlines)) return null;

        (TaxiNode A, TaxiNode B)? best = null;
        double nearest = double.MaxValue;
        foreach (var edges in graph.Adjacency.Values)
        {
            foreach (var edge in edges)
            {
                if (TaxiGraph.IsStandBridge(edge)) continue;
                if (!graph.Nodes.TryGetValue(edge.FromNodeId, out var a)
                    || !graph.Nodes.TryGetValue(edge.ToNodeId, out var b)) continue;
                if (requiredComponentId.HasValue && a.ComponentId != requiredComponentId.Value) continue;

                double off = TaxiGraph.PerpendicularDistanceMetersStatic(
                    lat, lon, a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                if (off >= nearest || off > PavementTolerance.ForWidthFeet(edge.WidthFeet)) continue;
                nearest = off;
                // At a stand the lead-in is the nearest line, and the taxi line in front of the stand is not
                // one the aircraft stands on, however close it runs (KORD K 20: 24 m).
                best = TaxiGraph.IsParkingLeadIn(edge) ? null : (a, b);
            }
        }
        return best;
    }

    /// <summary>
    /// The start to use instead of <paramref name="picked"/>: the end of the aircraft's own line ahead of the
    /// nose, or the end behind when the way to the destination from the end ahead comes straight back along the
    /// line. <paramref name="picked"/> itself when it is close, when the straight way to it stays on mapped
    /// pavement (EDDF 07C, vacated on L17: the line's own end led back over the runway, the pick did not),
    /// when it is an end of that line, or when the aircraft is on no line.
    /// </summary>
    public static TaxiNode Start(TaxiGraph graph, PavementMap? pavement, double lat, double lon, double headingTrue,
        int destinationNodeId, int? requiredComponentId, TaxiNode picked)
    {
        if (TaxiGraph.FastDistanceMeters(lat, lon, picked.Latitude, picked.Longitude) <= KeepPickedWithinMetres) return picked;
        if (pavement != null && pavement.HoldsLine(lat, lon, picked.Latitude, picked.Longitude)) return picked;
        if (Find(graph, lat, lon, requiredComponentId) is not { } line) return picked;
        if (picked.NodeId == line.A.NodeId || picked.NodeId == line.B.NodeId) return picked;

        double OffNose(TaxiNode n) => Math.Abs(TaxiGraph.NormalizeAngle(
            NavigationCalculator.CalculateBearing(lat, lon, n.Latitude, n.Longitude) - headingTrue));
        var (ahead, behind) = OffNose(line.A) <= OffNose(line.B) ? (line.A, line.B) : (line.B, line.A);
        if (ahead.NodeId == destinationNodeId) return ahead;

        var onward = new TaxiRouter(graph).FindShortestPath(ahead.NodeId, destinationNodeId);
        if (onward == null || onward.Segments.Count == 0) return picked;
        return onward.Segments[0].ToNode.NodeId == behind.NodeId ? behind : ahead;
    }
}
