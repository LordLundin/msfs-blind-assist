// Pins OwnTaxiLine: a route starts on the taxi line under the aircraft, not on a nearer node of a parallel
// one. WSSS 2026-12-26: on W, its ends 107 m behind and 266 m ahead, the route started on U2 98 m to the
// side and the tone led across the ground between them.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class OwnTaxiLineTests
{
    private const double MetresPerDegree = 111_320.0;

    // Built around 0,0 so a degree of longitude is as long as one of latitude.
    private static double Deg(double metres) => metres / MetresPerDegree;

    private static void Node(TaxiGraph graph, int id, double east, double north)
        => graph.Nodes[id] = new TaxiNode { NodeId = id, Latitude = Deg(north), Longitude = Deg(east), ComponentId = 1 };

    private static void Edge(TaxiGraph graph, int from, int to, string name, string type = "PT")
    {
        foreach (var (a, b) in new[] { (from, to), (to, from) })
        {
            if (!graph.Adjacency.TryGetValue(a, out var edges)) graph.Adjacency[a] = edges = new List<TaxiEdge>();
            edges.Add(new TaxiEdge
            {
                FromNodeId = a, ToNodeId = b, TaxiwayName = name, PathType = type, WidthFeet = 75.0,
                DistanceMeters = TaxiGraph.FastDistanceMeters(graph.Nodes[a].Latitude, graph.Nodes[a].Longitude,
                    graph.Nodes[b].Latitude, graph.Nodes[b].Longitude),
                BearingDegrees = NavigationCalculator.CalculateBearing(graph.Nodes[a].Latitude, graph.Nodes[a].Longitude,
                    graph.Nodes[b].Latitude, graph.Nodes[b].Longitude),
            });
        }
    }

    // W runs north from (0,-100) to (0,270); U2 runs parallel 98 m east, with a node abeam the aircraft at 0,0.
    // Both reach the stand at (98,400): W over its north end.
    private static TaxiGraph Changi(string wType = "PT")
    {
        var graph = new TaxiGraph();
        Node(graph, 1, 0, -100); Node(graph, 2, 0, 270);
        Node(graph, 3, 98, 20); Node(graph, 4, 98, 270); Node(graph, 5, 98, 400); Node(graph, 6, 98, -100);
        Edge(graph, 1, 2, "W", wType);
        Edge(graph, 3, 4, "U2"); Edge(graph, 4, 5, "U2"); Edge(graph, 2, 4, "V8"); Edge(graph, 6, 3, "U2");
        return graph;
    }

    private static TaxiNode Start(TaxiGraph graph, double heading, int destination, int picked)
        => OwnTaxiLine.Start(graph, PavementMap.Build(graph), 0.0, 0.0, heading, destination, 1, graph.Nodes[picked]);

    [Fact]
    public void A_pick_the_aircraft_can_reach_over_mapped_pavement_stays()
    {
        var graph = Changi();
        Node(graph, 9, 0, 80);
        Edge(graph, 9, 3, "L17");   // its own node 80 m up the same pavement

        Assert.Equal(9, Start(graph, heading: 0.0, destination: 5, picked: 9).NodeId);
    }

    [Fact]
    public void The_far_end_of_the_aircrafts_own_line_replaces_a_nearer_node_of_a_parallel_taxiway()
        => Assert.Equal(2, Start(Changi(), heading: 0.0, destination: 5, picked: 3).NodeId);

    [Fact]
    public void The_end_behind_is_taken_when_the_way_from_the_end_ahead_comes_back_along_the_line()
    {
        var graph = Changi();
        Node(graph, 7, 0, -300);
        Edge(graph, 1, 7, "W");

        Assert.Equal(1, Start(graph, heading: 0.0, destination: 7, picked: 3).NodeId);
    }

    [Fact]
    public void A_close_pick_and_an_end_of_the_line_stay()
    {
        var graph = Changi();
        Node(graph, 8, 40, 10);

        Assert.Equal(8, Start(graph, heading: 0.0, destination: 5, picked: 8).NodeId);
        Assert.Equal(1, Start(graph, heading: 0.0, destination: 5, picked: 1).NodeId);
    }

    [Fact]
    public void At_a_stand_the_taxi_line_in_front_of_it_is_not_the_aircrafts_own()
    {
        var graph = Changi();
        Node(graph, 10, 22, 0); Node(graph, 11, 22, -40);
        Edge(graph, 10, 11, "", "P");   // the stand's lead-in, 22 m from W, with the aircraft on it

        Assert.Null(OwnTaxiLine.Find(graph, Deg(-10), Deg(22), 1));
        Assert.NotNull(OwnTaxiLine.Find(graph, Deg(-10), Deg(2), 1));
    }

    [Fact]
    public void Off_every_line_or_on_a_stand_lead_in_the_pick_stays()
    {
        Assert.Equal(3, Start(Changi(wType: "P"), heading: 0.0, destination: 5, picked: 3).NodeId);
        Assert.Null(OwnTaxiLine.Find(Changi(), Deg(0), Deg(45), 1));
    }
}
