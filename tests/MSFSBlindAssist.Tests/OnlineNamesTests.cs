// Pins TaxiGraph.OnlineNames.cs: a clearance follows a taxiway by its online name where the scenery still uses
// an old one. WSSS 2026-12-26: "via S, T" while the scenery says SC2 and EP, and only a few pieces the
// scenery leaves unnamed took the names S and T.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class TaxiGraphOnlineNamesTests
{
    private const double M = 111132.0;

    private static TaxiPath P(double x1, double y1, double x2, double y2, string name, params string[] online) => new()
    {
        StartLat = y1 / M, StartLon = x1 / M, EndLat = y2 / M, EndLon = x2 / M,
        Name = name, Type = "PT", StartType = "N", EndType = "N", Width = 75.0, Aliases = online.ToList(),
    };

    private static TaxiPath Online(double x1, double y1, double x2, double y2, string name)
    {
        var path = P(x1, y1, x2, y2, name);
        path.NameFromOnlineSource = true;
        return path;
    }

    private static int NodeAt(TaxiGraph g, double x, double y)
        => g.Nodes.Values.OrderBy(n => TaxiGraph.FastDistanceMeters(y / M, x / M, n.Latitude, n.Longitude)).First().NodeId;

    // SC2 (online S) runs east from 0 to 900, its first 100 m unnamed in the scenery and so stored as S; EP
    // (online T) goes on south from there, its first 50 m stored as T. A shorter unnamed way cuts the corner.
    private static List<TaxiPath> Changi() => new()
    {
        Online(0, 0, 100, 0, "S"),
        P(100, 0, 500, 0, "SC2", "S"), P(500, 0, 900, 0, "SC2", "S"),
        Online(900, 0, 900, -50, "T"),
        P(900, -50, 900, -400, "EP", "T"), P(900, -400, 900, -800, "EP", "T"),
        P(100, 0, 900, -800, ""),
        // A piece of a crossing taxiway that lay under the online T, on its own.
        P(300, -600, 330, -600, "E9", "T"),
    };

    private static TaxiGraph Build(List<TaxiPath> paths)
        => TaxiGraph.Build(paths, new List<ParkingSpot>(), new List<StartPosition>(), new List<Runway>());

    private static TaxiRoute Route(TaxiGraph g, params string[] clearance)
        => new TaxiRouter(g).FindConstrainedPath(NodeAt(g, 0, 0), NodeAt(g, 900, -800), clearance.ToList())!;

    private static string[] Names(TaxiRoute route)
        => route.Segments.Select(s => s.TaxiwayName).Aggregate(new List<string>(), (seen, n) =>
        {
            if (seen.Count == 0 || seen[^1] != n) seen.Add(n);
            return seen;
        }).ToArray();

    [Fact]
    public void The_clearance_is_followed_by_its_online_names_and_read_back_in_them()
    {
        var route = Route(Build(Changi()), "S", "T");

        Assert.Null(route.ConstrainedFallbackReason);
        Assert.Equal(new[] { "S", "T" }, Names(route));
        Assert.Equal(1700.0, route.TotalDistanceMeters, 5.0);
        Assert.Contains(route.Segments, s => s.SceneryTaxiwayName == "SC2");
    }

    [Fact]
    public void The_scenerys_names_stay_as_they_are_for_everything_else()
    {
        var g = Build(Changi());

        Assert.Equal(new[] { "SC2" }, g.Nodes[NodeAt(g, 500, 0)].TaxiwayNames.ToArray());
        Assert.Equal(new[] { "S", "SC2", "T", "EP" }, Names(Route(g, "SC2", "EP")));
        Assert.Null(Route(g, "SC2", "EP").Segments.Last().SceneryTaxiwayName);
    }

    [Fact]
    public void A_taxiway_the_scenery_names_itself_is_never_another_one()
    {
        var paths = Changi();
        paths.Add(P(0, 300, 200, 300, "S"));   // the scenery's own S, elsewhere
        var g = Build(paths);

        Assert.DoesNotContain(NodeAt(g, 500, 0), g.GetNodesOnTaxiway("S"));
        Assert.Contains(NodeAt(g, 500, 0), g.GetNodesOnTaxiway("SC2"));
        Assert.Contains(NodeAt(g, 900, -400), g.GetNodesOnTaxiway("T"));   // T is still online only
    }

    [Fact]
    public void A_short_piece_of_a_crossing_taxiway_does_not_become_the_online_one()
    {
        var g = Build(Changi());

        Assert.DoesNotContain(NodeAt(g, 300, -600), g.GetNodesOnTaxiway("T"));
    }

    [Fact]
    public void A_piece_with_two_online_names_keeps_the_one_the_route_is_on()
    {
        var g = Build(new List<TaxiPath>
        {
            P(0, 0, 200, 0, "U4", "V9"), P(200, 0, 400, 0, "U4", "V9", "V11"), P(400, 0, 600, 0, "U4", "V11"),
        });
        var route = new TaxiRouter(g).FindConstrainedPath(NodeAt(g, 0, 0), NodeAt(g, 600, 0), new List<string> { "V9", "V11" })!;

        Assert.Equal(new[] { "V9", "V11" }, Names(route));
        Assert.Equal("V9", route.Segments[1].TaxiwayName);
    }
}
