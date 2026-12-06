using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [DA40S-6]: HelpText reaches the pilot on buttons only. A typed field says its units and range through
/// EntryHelpText; every other row's facts live in its name or the hotkey guide's PANEL NOTES.
/// </summary>
public class C680PanelHelpTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    [Fact]
    public void OnlyButtonsCarryHelpText()
        => Assert.Empty(Vars.Where(kv => kv.Value.HelpText != null && !kv.Value.RenderAsButton).Select(kv => kv.Key));

    [Fact]
    public void EveryTypedFieldSaysItsUnitsRangeAndEnter()
    {
        var typed = Vars.Where(kv => kv.Key.Contains("_SET") && kv.Value.UpdateFrequency == UpdateFrequency.Never).ToList();
        Assert.NotEmpty(typed);
        Assert.All(typed, kv =>
        {
            Assert.NotNull(kv.Value.EntryHelpText);
            Assert.Contains(kv.Value.Units, kv.Value.EntryHelpText);
            Assert.EndsWith("Press Enter to set.", kv.Value.EntryHelpText);
        });
    }

    [Fact]
    public void ATypedFieldsHelpNamesItsRange()
        => Assert.Equal("Units: feet. Range: 100 to 47000, rounded to 100. Press Enter to set.", Vars["C680_AP_ALT_SET"].EntryHelpText);
}
