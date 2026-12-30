// Pins RunwayEntryExtension: a departure's entry path that stops beside the runway is carried on along the
// taxi lines onto its pavement. WSSS 02C by T13, 2026-12-26: the route ended 9 m short of the edge and the
// lineup tone cut across the grass from the hold line.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class RunwayEntryExtensionTests
{
    private const double MetresPerDegree = 111_132.0;
    private static double Deg(double metres) => metres / MetresPerDegree;

    private static TaxiNode Node(TaxiGraph graph, int id, double east, double north)
        => graph.Nodes[id] = new TaxiNode { NodeId = id, Latitude = Deg(north), Longitude = Deg(east), ComponentId = 1 };

    private static void Edge(TaxiGraph graph, int from, int to, string name)
    {
        foreach (var (a, b) in new[] { (from, to), (to, from) })
        {
            var (na, nb) = (graph.Nodes[a], graph.Nodes[b]);
            if (!graph.Adjacency.TryGetValue(a, out var edges)) graph.Adjacency[a] = edges = new List<TaxiEdge>();
            edges.Add(new TaxiEdge
            {
                FromNodeId = a, ToNodeId = b, TaxiwayName = name, PathType = "PT", WidthFeet = 75.0,
                DistanceMeters = TaxiGraph.FastDistanceMeters(na.Latitude, na.Longitude, nb.Latitude, nb.Longitude),
                BearingDegrees = NavigationCalculator.CalculateBearing(na.Latitude, na.Longitude, nb.Latitude, nb.Longitude),
            });
        }
    }

    // Runway 36/18 runs north from 0,0, 30 m to each side. T13 comes in from the west 100 m up it:
    // hold line 120 m out, a node 38 m out, the next on the centreline.
    private static (TaxiGraph Graph, RunwayShape Runway) T13(string lastPiece = "T13", bool withLastPiece = true)
    {
        var graph = new TaxiGraph();
        Node(graph, 1, -120, 100); Node(graph, 2, -38, 100); Node(graph, 3, -2, 100);
        Edge(graph, 1, 2, "T13");
        if (withLastPiece) Edge(graph, 2, 3, lastPiece);
        var line = new TaxiGraph.RunwayCenterline
        {
            Name1 = "36", Name2 = "18", Lat1 = 0, Lon1 = 0, Lat2 = Deg(3000), Lon2 = 0, HalfWidthMeters = 30.0,
        };
        return (graph, RunwayShape.For(line));
    }

    private static int[]? Find((TaxiGraph Graph, RunwayShape Runway) at, params int[] path)
        => RunwayEntryExtension.Find(at.Graph, path.Select(id => at.Graph.Nodes[id]).ToList(), at.Runway, 90.0, "T13")
            ?.Select(n => n.NodeId).ToArray();

    [Fact]
    public void The_entry_path_goes_on_along_its_taxiway_to_the_runway()
        => Assert.Equal(new[] { 3 }, Find(T13(), 1, 2));

    [Fact]
    public void An_unnamed_last_piece_is_followed_when_the_taxiway_itself_does_not_get_there()
        => Assert.Equal(new[] { 3 }, Find(T13(lastPiece: ""), 1, 2));

    [Fact]
    public void A_route_that_ends_at_the_hold_line_is_carried_on_from_there()
        => Assert.Equal(new[] { 2, 3 }, Find(T13(), 1));

    [Fact]
    public void Its_own_taxiway_wins_over_a_shorter_way()
    {
        var at = T13(withLastPiece: false);
        Node(at.Graph, 4, -29, 100); Node(at.Graph, 5, -35, 130); Node(at.Graph, 6, -2, 140);
        Edge(at.Graph, 2, 4, "");
        Edge(at.Graph, 2, 5, "T13"); Edge(at.Graph, 5, 6, "T13");

        Assert.Equal(new[] { 5, 6 }, Find(at, 1, 2));
    }

    [Fact]
    public void A_path_that_goes_out_and_back_over_itself_is_not_carried_on()
    {
        var at = T13();
        Node(at.Graph, 12, -60, 60);
        Edge(at.Graph, 2, 12, "T13");

        Assert.Null(Find(at, 1, 2, 12, 2));
    }

    [Fact]
    public void Nothing_leads_on_no_way_back_and_nothing_too_long()
    {
        Assert.Null(Find(T13(withLastPiece: false), 1, 2));

        var back = T13(withLastPiece: false);
        Node(back.Graph, 7, -80, 90); Node(back.Graph, 8, -2, 60);
        Edge(back.Graph, 2, 7, "T13"); Edge(back.Graph, 7, 8, "T13");
        Assert.Null(Find(back, 1, 2));

        var far = T13(withLastPiece: false);
        Node(far.Graph, 9, -38, 260); Node(far.Graph, 10, -2, 260);
        Edge(far.Graph, 2, 9, "T13"); Edge(far.Graph, 9, 10, "T13");
        Assert.Null(Find(far, 1, 2));
    }
}
