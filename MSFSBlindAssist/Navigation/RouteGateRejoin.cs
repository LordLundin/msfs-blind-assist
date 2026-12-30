using MSFSBlindAssist.Database.Models;

namespace MSFSBlindAssist.Navigation;

/// <summary>
/// The way back to a stand for an aircraft that left its route close to it [RTE-47]. CYVR gate 50,
/// 2026-12-27: 60 m off the line and 140 m from the stand, the tone stayed on a point of the lead-in and the
/// aircraft circled it, while another line of the same taxiway ran 15 m away, the way it was already going.
/// </summary>
public static class RouteGateRejoin
{
    /// <summary>A line farther to the side than this is not one to join: the tone could only point across what lies between.</summary>
    public const double MaxGapMetres = 60.0;

    /// <summary>How far along the line the aircraft is led to join it: the taxi tone's own shortest look-ahead.</summary>
    public const double JoinAheadMetres = 50.0;

    /// <summary>A line is ahead when it runs no more than this off the nose and is joined at a point no more than this off it.</summary>
    public const double AheadDegrees = 90.0;

    /// <summary>The same limit for turning back to a line of the route just left; past it lies a turnaround.</summary>
    public const double TurnBackDegrees = 150.0;

    /// <param name="Route">Starts with the line joined, from the end behind the aircraft.</param>
    /// <param name="GapMetres">From the aircraft to that line.</param>
    /// <param name="AheadMetres">What is left of the route from beside the aircraft.</param>
    /// <param name="JoinBearingTrue">From the aircraft to where it joins that line.</param>
    public sealed record Way(TaxiRoute Route, double GapMetres, double AheadMetres, double JoinBearingTrue);

    /// <summary>
    /// "Off route. Turn right, back to taxiway 6." for a way back that is the rest of the route the aircraft
    /// left: nothing about that route changed, so it is not read out again. <paramref name="toneErrorDegrees"/>
    /// is what the tone asks for (negative = left), so the words and the tone never name different sides.
    /// </summary>
    public static string BackOnRouteText(string taxiwayName, double toneErrorDegrees)
    {
        string line = string.IsNullOrEmpty(taxiwayName) ? "the route" : $"taxiway {taxiwayName}";
        return Math.Abs(toneErrorDegrees) < 20.0 ? $"Off route. Straight on to {line}."
            : $"Off route. Turn {(toneErrorDegrees < 0 ? "left" : "right")}, back to {line}.";
    }

    /// <summary>Whether a way back is the end of the route given, node for node.</summary>
    public static bool IsRestOf(TaxiRoute way, TaxiRoute? route)
    {
        int skip = (route?.Segments.Count ?? 0) - way.Segments.Count;
        return skip >= 0 && way.Segments.Zip(route!.Segments.Skip(skip)).All(
            p => p.First.FromNode.NodeId == p.Second.FromNode.NodeId && p.First.ToNode.NodeId == p.Second.ToNode.NodeId);
    }

    /// <summary>
    /// The way to the stand to lead the aircraft along: the shortest that begins on a line ahead of the nose,
    /// reached over mapped pavement; with none, the shortest that turns back to a line of
    /// <paramref name="left"/>, the route it has just left, over the ground it has just rolled over. Never one
    /// that turns straight back along the line joined, meets a runway, or is longer than
    /// <paramref name="maxAheadMetres"/>; null when there is none.
    /// </summary>
    public static Way? Find(TaxiGraph graph, PavementMap pavement, IReadOnlyList<TaxiRouteSegment> left,
        double lat, double lon, double headingTrue, int destinationNodeId, double maxAheadMetres)
        => Shortest(graph, lat, lon, headingTrue, destinationNodeId, maxAheadMetres, AheadDegrees,
               (_, joinLat, joinLon) => pavement.HoldsLine(lat, lon, joinLat, joinLon))
           ?? Shortest(graph, lat, lon, headingTrue, destinationNodeId, maxAheadMetres, TurnBackDegrees,
               (edge, _, _) => left.Any(s => s.FromNode.NodeId == edge.FromNodeId && s.ToNode.NodeId == edge.ToNodeId));

    private static Way? Shortest(TaxiGraph graph, double lat, double lon, double headingTrue, int destinationNodeId,
        double maxAheadMetres, double maxTurnDegrees, Func<TaxiEdge, double, double, bool> reachable)
    {
        if (!graph.Nodes.TryGetValue(destinationNodeId, out var destination)) return null;

        var lines = new List<(TaxiEdge Edge, double Gap, double Left, double JoinBearing)>();
        foreach (var edges in graph.Adjacency.Values)
        {
            foreach (var edge in edges)
            {
                if (TaxiGraph.IsStandBridge(edge) || edge.FromNodeId == destinationNodeId) continue;
                bool intoStand = edge.ToNodeId == destinationNodeId;
                if (TaxiGraph.IsParkingLeadIn(edge) && !intoStand) continue;
                if (OffNose(headingTrue, edge.BearingDegrees) > maxTurnDegrees) continue;
                if (!graph.Nodes.TryGetValue(edge.FromNodeId, out var a) || !graph.Nodes.TryGetValue(edge.ToNodeId, out var b)) continue;
                if (a.ComponentId != destination.ComponentId) continue;

                double gap = TaxiGraph.PerpendicularDistanceMetersStatic(lat, lon, a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                double length = TaxiGraph.FastDistanceMeters(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                if (gap > MaxGapMetres || length < 1.0) continue;

                double beside = AlongMetres(lat, lon, a, b, length);
                double join = Math.Min(length, beside + JoinAheadMetres) / length;
                double joinLat = a.Latitude + (b.Latitude - a.Latitude) * join;
                double joinLon = a.Longitude + (b.Longitude - a.Longitude) * join;
                double joinBearing = NavigationCalculator.CalculateBearing(lat, lon, joinLat, joinLon);
                if (OffNose(headingTrue, joinBearing) > maxTurnDegrees) continue;
                // The map leaves stand lead-ins out: beside the stand's own, its width decides.
                if (!(intoStand && gap <= PavementTolerance.ForWidthFeet(edge.WidthFeet)) && !reachable(edge, joinLat, joinLon)) continue;
                lines.Add((edge, gap, length - beside, joinBearing));
            }
        }

        Way? best = null;
        double bestMetres = double.MaxValue;
        foreach (var (edge, gap, left, joinBearing) in lines.OrderBy(l => l.Gap + l.Left))
        {
            if (gap + left >= bestMetres) break;
            var router = new TaxiRouter(graph);
            router.BlockedNodes.Add(edge.FromNodeId);   // onward, never straight back along the line
            var nodeIds = new List<int> { edge.FromNodeId, edge.ToNodeId };
            if (edge.ToNodeId != destinationNodeId)
            {
                var onward = router.FindShortestPath(edge.ToNodeId, destinationNodeId);
                if (onward == null || onward.Segments.Count == 0) continue;
                nodeIds.AddRange(onward.Segments.Select(s => s.ToNode.NodeId));
            }
            var route = router.BuildRouteThrough(nodeIds);
            if (route == null || route.Segments.Count == 0) continue;
            double ahead = left + route.Segments.Skip(1).Sum(s => s.DistanceMeters);
            if (ahead > maxAheadMetres || gap + ahead >= bestMetres) continue;
            if (nodeIds.Any(id => RunwayPavement.IsOnPavement(
                    graph.Nodes[id].Latitude, graph.Nodes[id].Longitude, graph.RunwayCenterlines))) continue;
            best = new Way(route, gap, ahead, joinBearing);
            bestMetres = gap + ahead;
        }
        return best;
    }

    /// <summary>The distance and true bearing to the nearest taxi line of the stand's network; null when there is none.</summary>
    public static (double Metres, double BearingTrue)? NearestLine(TaxiGraph graph, double lat, double lon, int destinationNodeId)
    {
        if (!graph.Nodes.TryGetValue(destinationNodeId, out var destination)) return null;
        (double Metres, double BearingTrue)? best = null;
        foreach (var edges in graph.Adjacency.Values)
        {
            foreach (var edge in edges)
            {
                if (edge.FromNodeId >= edge.ToNodeId || TaxiGraph.IsStandBridge(edge) || TaxiGraph.IsParkingLeadIn(edge)) continue;
                if (!graph.Nodes.TryGetValue(edge.FromNodeId, out var a) || !graph.Nodes.TryGetValue(edge.ToNodeId, out var b)) continue;
                if (a.ComponentId != destination.ComponentId) continue;
                double gap = TaxiGraph.PerpendicularDistanceMetersStatic(lat, lon, a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                if (best != null && gap >= best.Value.Metres) continue;
                double length = TaxiGraph.FastDistanceMeters(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                double t = length < 1.0 ? 0.0 : AlongMetres(lat, lon, a, b, length) / length;
                best = (gap, NavigationCalculator.CalculateBearing(lat, lon,
                    a.Latitude + (b.Latitude - a.Latitude) * t, a.Longitude + (b.Longitude - a.Longitude) * t));
            }
        }
        return best;
    }

    /// <summary>Metres from the aircraft to the nearest of the segments; infinite for none.</summary>
    public static double MetresFromRoute(IReadOnlyList<TaxiRouteSegment> segments, double lat, double lon)
        => segments.Count == 0 ? double.PositiveInfinity
            : segments.Min(s => TaxiGraph.PerpendicularDistanceMetersStatic(lat, lon,
                s.FromNode.Latitude, s.FromNode.Longitude, s.ToNode.Latitude, s.ToNode.Longitude));

    private static double OffNose(double headingTrue, double bearing) => Math.Abs(TaxiGraph.NormalizeAngle(bearing - headingTrue));

    /// <summary>How far along a to b the point beside the aircraft lies, kept on the line.</summary>
    private static double AlongMetres(double lat, double lon, TaxiNode a, TaxiNode b, double length)
    {
        double cos = Math.Cos(a.Latitude * Math.PI / 180.0);
        double dx = (b.Longitude - a.Longitude) * cos, dy = b.Latitude - a.Latitude;
        double t = ((lon - a.Longitude) * cos * dx + (lat - a.Latitude) * dy) / (dx * dx + dy * dy);
        return Math.Clamp(t, 0.0, 1.0) * length;
    }
}
