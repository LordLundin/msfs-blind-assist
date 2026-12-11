using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Alt+S Page list from the GTC agent's paneButtons() reply (the touchscreen's own
/// GtcDesignatedPaneButtons), in the shape tools/c680-efb-test/gtc-pane-buttons.test.js pins.
/// </summary>
public class C680MfdPagesTests
{
    // MFD Home with the map on the pane (Map selected), on MSFS 2020 where the vendor's Checklist is a
    // disabled plain button and so not a selector at all; the touchscreen on Home.
    private const string HomeOnly = """
        {"ok":true,"pane":1,"home":"MfdHome","active":"MfdHome","buttons":[
          {"view":"MfdHome","page":"MFD Home","label":"Map","selected":true,"enabled":true},
          {"view":"MfdHome","page":"MFD Home","label":"Traffic","selected":false,"enabled":true},
          {"view":"MfdHome","page":"MFD Home","label":"Weather","selected":false,"enabled":true}]}
        """;

    // The touchscreen on the vendor's Aircraft Systems page: Home is still rendered (Static).
    private const string WithSystems = """
        {"ok":true,"pane":1,"home":"MfdHome","active":"AircraftSystems","buttons":[
          {"view":"MfdHome","page":"MFD Home","label":"Map","selected":false,"enabled":true},
          {"view":"MfdHome","page":"MFD Home","label":"Traffic","selected":false,"enabled":true},
          {"view":"MfdHome","page":"MFD Home","label":"Weather","selected":false,"enabled":true},
          {"view":"AircraftSystems","page":"Aircraft Systems","label":"Summary","selected":false,"enabled":true},
          {"view":"AircraftSystems","page":"Aircraft Systems","label":"Hydraulics","selected":false,"enabled":true},
          {"view":"AircraftSystems","page":"Aircraft Systems","label":"Fuel","selected":false,"enabled":true},
          {"view":"AircraftSystems","page":"Aircraft Systems","label":"Electrical","selected":true,"enabled":true}]}
        """;

    [Fact]
    public void HomeSelectorsListWithoutAPressAndKeepTheirOwnLabel()
    {
        var read = C680MfdPages.Parse(HomeOnly)!;
        Assert.True(read.OnHome);
        Assert.False(read.HasOtherPage);
        var pages = C680MfdPages.Pages(read.Buttons, read.Home);
        Assert.Equal(new[] { "Map", "Traffic", "Weather" }, pages.Select(p => p.Label));
        Assert.All(pages, p => Assert.Null(p.Via));
    }

    [Fact]
    public void AnotherPagesSelectorsArePressedThroughThatPagesTitle()
    {
        var read = C680MfdPages.Parse(WithSystems)!;
        Assert.False(read.OnHome);
        Assert.True(read.HasOtherPage);
        var pages = C680MfdPages.Pages(read.Buttons, read.Home);
        Assert.Equal(new[] { "Map", "Traffic", "Weather", "Summary", "Hydraulics", "Fuel", "Electrical" }, pages.Select(p => p.Label));
        Assert.Equal("Aircraft Systems", pages.Single(p => p.Label == "Fuel").Via);
    }

    [Fact]
    public void ATransientPageKeepsWhatWasReadWhileItWasOpen()
    {
        var first = C680MfdPages.Parse(WithSystems)!;
        var later = C680MfdPages.Parse(HomeOnly)!;   // Aircraft Systems closed: absent from the tree
        var merged = C680MfdPages.Merge(C680MfdPages.Merge(new List<C680MfdPages.Button>(), first.Buttons), later.Buttons);
        var pages = C680MfdPages.Pages(merged, later.Home);
        Assert.Equal(new[] { "Map", "Traffic", "Weather", "Summary", "Hydraulics", "Fuel", "Electrical" }, pages.Select(p => p.Label));
        Assert.True(merged.Single(b => b.Label == "Map").Selected, "the fresh Home read replaced the old one");
    }

    [Fact]
    public void ADisabledSelectorIsNotListed()
    {
        var buttons = new List<C680MfdPages.Button>
        {
            new("MfdHome", "MFD Home", "Map", false, true),
            new("MfdHome", "MFD Home", "Checklist", false, false),
        };
        Assert.Equal(new[] { "Map" }, C680MfdPages.Pages(buttons, "MfdHome").Select(p => p.Label));
    }

    [Fact]
    public void ASelectedSelectorIsShownAndNeverPressedAgain()
    {
        var read = C680MfdPages.Parse(HomeOnly)!;
        Assert.True(C680MfdPages.IsShown(read.Buttons, "Map"));
        Assert.False(C680MfdPages.IsShown(read.Buttons, "Traffic"));
    }

    [Fact]
    public void AnUnansweredOrFailedReadIsNull()
    {
        Assert.Null(C680MfdPages.Parse(""));
        Assert.Null(C680MfdPages.Parse("{not json"));
        Assert.Null(C680MfdPages.Parse("""{"ok":false,"error":"no gtcService","buttons":[]}"""));
    }
}
