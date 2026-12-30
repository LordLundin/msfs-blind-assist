namespace MSFSBlindAssist.Navigation;

/// <summary>
/// When a cleared route is measured and led in from a node AHEAD of the aircraft instead of the
/// nearest node (<c>TaxiGuidanceManager.RouteStartAnchor</c>). The nearest node can lie behind an
/// aircraft stopped on a taxiway — KBOS 2026-11-28: the previous leg's stop node, 20 m behind on A,
/// made the next leg open by turning round up A. Pure, so the thresholds are pinned by tests.
/// </summary>
public static class RouteStartAnchorLaw
{
    /// <summary>A node this close is under the aircraft, whatever its bearing: never "behind".</summary>
    public const double UnderAircraftMetres = 5.0;

    /// <summary>More than this off the nose is behind (the same ±90° "ahead" the heading-aware picker uses).</summary>
    public const double BehindDegrees = 90.0;

    /// <summary>A node ahead is taken only when it is at most this much further than the nearest node.</summary>
    public const double AheadExtraMetres = 60.0;

    /// <summary>
    /// A parking node within this of the aircraft means it is at a stand, where the nearest node stays:
    /// before pushback "ahead" is the terminal, and the node ahead may be the next stand's lead-in.
    /// </summary>
    public const double StandRadiusMetres = 50.0;

    /// <summary>Whether the nearest node, this far away and this many degrees off the nose, is behind the aircraft.</summary>
    public static bool NearestIsBehind(double nearestMetres, double degreesOffNose)
        => nearestMetres >= UnderAircraftMetres && degreesOffNose > BehindDegrees;

    /// <summary>Whether a node ahead at <paramref name="aheadMetres"/> replaces a nearest node behind at <paramref name="nearestMetres"/>.</summary>
    public static bool Prefer(double nearestMetres, double aheadMetres)
        => aheadMetres <= nearestMetres + AheadExtraMetres;

    /// <summary>
    /// Whether a route with no clearance starts at the nearest node although a node lies ahead: the one
    /// ahead is a far start (<see cref="RouteStartGate.FAR_START_WARN_M"/>) and not nearly as close. The tone
    /// can only point straight at a start node, so ESGG 2026-12-26 led from the stands at a node 224 m away
    /// across the apron while a mapped stand lead-in lay 40 m behind the nose. Never for a nearest node that is
    /// a far start itself: that only swaps one straight line for another. ENAT Parking 21 to 29 was refused,
    /// the way to the node ahead crossing runway 11, and swapped it became a route across 97 m of grass.
    /// </summary>
    public static bool NearestReplacesFarAhead(double nearestMetres, double aheadMetres)
        => nearestMetres <= RouteStartGate.FAR_START_WARN_M
           && aheadMetres > RouteStartGate.FAR_START_WARN_M && !Prefer(nearestMetres, aheadMetres);
}
