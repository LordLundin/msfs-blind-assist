using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The weights the hotkeys read. Doors, service panels, ground equipment, fuel and payload loading
/// and the water system belong to the vendor EFB (its Access, Services and Payload tabs operate
/// them, through the EFB window), so they are not panels here.
/// </summary>
public partial class SkywardC680Definition
{
    private static readonly (string Key, string LVar, string Name)[] TakeoffLandingSpeeds =
    {
        ("C680_TOLD_V1", "SW_SOV_TOLD_V1", "Takeoff V1"),
        ("C680_TOLD_VR", "SW_SOV_TOLD_VR", "Takeoff VR"),
        ("C680_TOLD_V2", "SW_SOV_TOLD_V2", "Takeoff V2"),
        ("C680_TOLD_VREF", "SW_SOV_TOLD_VREF", "Landing VREF"),
        ("C680_TOLD_VAPP", "SW_SOV_TOLD_VAPP", "Landing VAPP"),
    };

    private static Dictionary<string, SimVarDefinition> BuildCabinVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        AddSimReadout(v, "C680_GROSS_WEIGHT", "TOTAL WEIGHT", "Gross Weight", "pounds", "F0");
        AddSimReadout(v, "C680_EMPTY_WEIGHT", "EMPTY WEIGHT", "Basic Empty Weight", "pounds", "F0");
        AddSimReadout(v, "C680_MAX_WEIGHT", "MAX GROSS WEIGHT", "Maximum Gross Weight", "pounds", "F0");
        foreach (var k in new[] { "C680_GROSS_WEIGHT", "C680_EMPTY_WEIGHT", "C680_MAX_WEIGHT" }) Cache(v, k);
        // The speeds the pilot accepted on the touchscreen's Takeoff and Landing Data, written by the
        // vendor plugin (SovereignMfdPlugins.js), knots, 0 until set. Shift+1 and Shift+4 read them.
        foreach (var (key, lvar, name) in TakeoffLandingSpeeds)
        {
            AddReadout(v, key, lvar, name, "number", "F0");
            Cache(v, key);
        }
        return v;
    }
}
