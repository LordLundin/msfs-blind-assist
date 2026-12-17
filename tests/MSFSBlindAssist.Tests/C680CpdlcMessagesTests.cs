using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Citation's CPDLC message call, from the MFD agent's cpdlc() reply. The messages are San Juan's on the
/// TJSJ to TFFR flight of 2026-12-17.
/// </summary>
public class C680CpdlcMessagesTests
{
    private static string Reply(string session, params string[] messages)
        => "{\"ok\":true,\"session\":\"" + session + "\",\"messages\":[" + string.Join(",", messages) + "]}";

    private static string Up(int id, params string[] lines)
        => "{\"id\":" + id + ",\"uplink\":true,\"lines\":[" + string.Join(",", lines.Select(l => "\"" + l + "\"")) + "]}";

    private static string Down(int id, string line)
        => "{\"id\":" + id + ",\"uplink\":false,\"lines\":[\"" + line + "\"]}";

    [Fact]
    public void AMessageFromTheControllerIsSaidOnce()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Empty(cpdlc.Feed(Reply("1")));                                   // the first reading is a baseline
        Assert.Equal(new[] { "CPDLC message: CLIMB MAINTAIN FL410" }, cpdlc.Feed(Reply("1", Up(9, "CLIMB MAINTAIN FL410"))));
        Assert.Empty(cpdlc.Feed(Reply("1", Up(9, "CLIMB MAINTAIN FL410"))));    // said once
    }

    [Fact]
    public void ThePilotsOwnAnswerIsNeverSaid()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Empty(cpdlc.Feed(Reply("1", Up(9, "CLIMB MAINTAIN FL410"))));
        Assert.Empty(cpdlc.Feed(Reply("1", Up(9, "CLIMB MAINTAIN FL410"), Down(11, "WILCO"))));
    }

    [Fact]
    public void MessagesAlreadyThereWhenBlindAssistStartsAreNotSaid()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Empty(cpdlc.Feed(Reply("1", Up(9, "CLIMB MAINTAIN FL410"), Up(13, "EXPECT ILUR2Z ARRIVAL"))));
        Assert.Equal(new[] { "CPDLC message: EXPECT DESCENT AT 1914Z" },
            cpdlc.Feed(Reply("1", Up(9, "CLIMB MAINTAIN FL410"), Up(13, "EXPECT ILUR2Z ARRIVAL"), Up(14, "EXPECT DESCENT AT 1914Z"))));
    }

    [Fact]
    public void TwoArrivingTogetherAreEachSaidAndOnlyTheFirstLineOfEach()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Empty(cpdlc.Feed(Reply("1")));
        Assert.Equal(new[] { "CPDLC message: EXPECT ILUR2Z ARRIVAL", "CPDLC message: DESCEND TO FL330" },
            cpdlc.Feed(Reply("1", Up(13, "EXPECT ILUR2Z ARRIVAL"), Up(14, "DESCEND TO FL330", "REPORT LEVEL"))));
    }

    [Fact]
    public void AMessageWithNoTextIsStillAnnounced()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Empty(cpdlc.Feed(Reply("1")));
        Assert.Equal(new[] { "CPDLC message" }, cpdlc.Feed(Reply("1", Up(9))));
    }

    [Fact]
    public void ANewAgentSessionIsABaselineAgain()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Empty(cpdlc.Feed(Reply("1")));
        // The avionics reloaded: the ids start again, and what is there now was not just received.
        Assert.Empty(cpdlc.Feed(Reply("2", Up(1, "CONFIRM ROUTING"))));
        Assert.Equal(new[] { "CPDLC message: CLIMB MAINTAIN FL410" }, cpdlc.Feed(Reply("2", Up(1, "CONFIRM ROUTING"), Up(2, "CLIMB MAINTAIN FL410"))));
    }

    [Fact]
    public void AnUnreadableReplyChangesNothingAndTheMessageIsSaidAfter()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Empty(cpdlc.Feed(Reply("1")));
        Assert.Empty(cpdlc.Feed(""));
        Assert.Empty(cpdlc.Feed("{\"ok\":false,\"error\":\"no wtg3000-mfd\"}"));
        Assert.Empty(cpdlc.Feed("not json"));
        Assert.Equal(new[] { "CPDLC message: CLIMB MAINTAIN FL410" }, cpdlc.Feed(Reply("1", Up(9, "CLIMB MAINTAIN FL410"))));
    }

    [Fact]
    public void AResetMakesTheNextReadingABaseline()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Empty(cpdlc.Feed(Reply("1")));
        cpdlc.Reset();
        Assert.Empty(cpdlc.Feed(Reply("1", Up(9, "CLIMB MAINTAIN FL410"))));
    }

    [Fact]
    public void TheCallHasItsOwnMonitorRow()
    {
        var v = new SkywardC680Definition().GetVariables();
        Assert.Equal("CPDLC Message", v[SkywardC680Definition.CpdlcMessageKey].DisplayName);
        Assert.True(v[SkywardC680Definition.CpdlcMessageKey].IsAnnounced);
        Assert.False(v[SkywardC680Definition.CpdlcMessageKey].ExcludeFromMonitorManager);
    }
}
