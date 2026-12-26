namespace MSFSBlindAssist.Database.Models;

/// <summary>
/// Represents a node in the taxi graph (intersection, hold-short point, or parking connector).
/// Nodes are created during graph construction by merging nearby endpoints.
/// </summary>
public class TaxiNode
{
    public int NodeId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public TaxiNodeType Type { get; set; } = TaxiNodeType.Normal;

    /// <summary>Names of all taxiways that pass through this node</summary>
    public HashSet<string> TaxiwayNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Taxiways that pass through this node by their online name only (TaxiGraph.OnlineNames.cs). Never spoken as they stand.</summary>
    public HashSet<string> OnlineTaxiwayNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the taxiway passes through this node, by the scenery's name or its online one: what a clearance asks.</summary>
    public bool IsOn(string? taxiway)
        => taxiway != null && (TaxiwayNames.Contains(taxiway) || OnlineTaxiwayNames.Contains(taxiway));

    /// <summary>If this is a parking connector node, the associated parking spot name</summary>
    public string? ParkingName { get; set; }

    /// <summary>If this is a hold-short node, the name of what to hold short of (runway or taxiway)</summary>
    public string? HoldShortName { get; set; }

    /// <summary>
    /// Connected-component ID of this node in the taxi graph. Two nodes can only be
    /// pathfound between each other if they share a ComponentId. Assigned at
    /// TaxiGraph.Build time via BFS over Adjacency. -1 means "not yet assigned"
    /// (a freshly-constructed node before Build's component pass runs).
    /// </summary>
    public int ComponentId { get; set; } = -1;
}

public enum TaxiNodeType
{
    Normal,
    HoldShort,
    ILSHoldShort,
    Parking
}
