// Pins RouteGateRejoin [RTE-47]: off the route close to its stand, the aircraft is led along a line ahead of
// it, else back to the line it left, else there is no way. CYVR gate 50, 2026-12-27: the tone stayed on one
// point of the lead-in and the aircraft circled it.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class RouteGateRejoinTests
{
    private const double MetresPerDegree = 111_320.0;
    private const int Stand = 9;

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

    // Taxiway 6 runs east along y = 0 to the stand's turn-off at (100,0); the stand lies south of it. A second
    // line of the same name runs east along y = 90 and comes back round the apron's east end.
    private static TaxiGraph Apron(bool withLoop = true)
    {
        var graph = new TaxiGraph();
        Node(graph, 1, 0, 0); Node(graph, 2, 100, 0); Node(graph, Stand, 100, -60);
        Node(graph, 3, 300, 0);
        Edge(graph, 1, 2, "6"); Edge(graph, 2, 3, "6"); Edge(graph, 2, Stand, "", "P");
        if (withLoop)
        {
            Node(graph, 4, 0, 90); Node(graph, 5, 300, 90);
            Edge(graph, 1, 4, "6"); Edge(graph, 4, 5, "6"); Edge(graph, 5, 3, "6");
        }
        return graph;
    }

    private static RouteGateRejoin.Way? Find(TaxiGraph graph, double east, double north, double heading, double max = 1000)
    {
        var left = new TaxiRouter(graph).BuildRouteThrough(new[] { 1, 2, Stand })!;
        return RouteGateRejoin.Find(graph, PavementMap.Build(graph), left.Segments, Deg(north), Deg(east), heading, Stand, max);
    }

    private static int[] Nodes(RouteGateRejoin.Way way)
        => way.Route.Segments.Select(s => s.FromNode.NodeId).Append(way.Route.Segments[^1].ToNode.NodeId).ToArray();

    [Fact]
    public void A_line_ahead_is_followed_round_never_straight_back()
    {
        var way = Find(Apron(), east: 100, north: 80, heading: 60);

        Assert.NotNull(way);
        Assert.Equal(new[] { 4, 5, 3, 2, Stand }, Nodes(way));
        Assert.InRange(way.GapMetres, 9, 11);
        Assert.InRange(way.AheadMetres, 540, 560);   // from beside the aircraft, not from node 4
    }

    [Fact]
    public void With_no_line_ahead_it_turns_back_to_the_line_it_left()
    {
        var way = Find(Apron(withLoop: false), east: 60, north: 45, heading: 0);

        Assert.NotNull(way);
        Assert.Equal(new[] { 1, 2, Stand }, Nodes(way));
    }

    [Fact]
    public void Pointing_away_from_every_line_there_is_no_way()
        => Assert.Null(Find(Apron(withLoop: false), east: 60, north: 45, heading: 290));

    [Fact]
    public void Too_far_from_every_line_there_is_no_way()
        => Assert.Null(Find(Apron(withLoop: false), east: 60, north: 75, heading: 90));

    [Fact]
    public void A_way_longer_than_allowed_is_not_taken()
        => Assert.Null(Find(Apron(), east: 100, north: 80, heading: 60, max: 300));

    [Fact]
    public void The_rest_of_the_route_is_recognised_node_for_node()
    {
        var router = new TaxiRouter(Apron());
        var route = router.BuildRouteThrough(new[] { 4, 1, 2, Stand })!;

        Assert.True(RouteGateRejoin.IsRestOf(router.BuildRouteThrough(new[] { 1, 2, Stand })!, route));
        Assert.False(RouteGateRejoin.IsRestOf(router.BuildRouteThrough(new[] { 3, 2, Stand })!, route));
        Assert.False(RouteGateRejoin.IsRestOf(route, null));
    }

    [Theory]
    [InlineData("6", 90, "Off route. Turn right, back to taxiway 6.")]
    [InlineData("6", -140, "Off route. Turn left, back to taxiway 6.")]
    [InlineData("", 45, "Off route. Turn right, back to the route.")]
    [InlineData("6", -5, "Off route. Straight on to taxiway 6.")]
    public void The_words_name_the_side_the_tone_is_on(string taxiway, double toneError, string expected)
        => Assert.Equal(expected, RouteGateRejoin.BackOnRouteText(taxiway, toneError));

    [Fact]
    public void The_nearest_line_leaves_the_stands_lead_ins_out()
    {
        var line = RouteGateRejoin.NearestLine(Apron(withLoop: false), Deg(-40), Deg(90), Stand);

        Assert.NotNull(line);
        Assert.InRange(line.Value.Metres, 39, 41);
        Assert.InRange(line.Value.BearingTrue is > 180 ? line.Value.BearingTrue - 360 : line.Value.BearingTrue, -1, 1);
    }
}
