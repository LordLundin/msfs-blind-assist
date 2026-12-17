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

    private static string Up(int id) => "{\"id\":" + id + ",\"uplink\":true}";

    private static string Down(int id) => "{\"id\":" + id + ",\"uplink\":false}";

    [Fact]
    public void AMessageFromTheControllerIsAnnouncedOnceAndWithoutItsText()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.False(cpdlc.Feed(Reply("1")));                 // the first reading is a baseline
        Assert.True(cpdlc.Feed(Reply("1", Up(9))));
        Assert.False(cpdlc.Feed(Reply("1", Up(9))));          // once
        Assert.Equal("CPDLC message", C680CpdlcMessages.Line);
    }

    [Fact]
    public void ThePilotsOwnAnswerIsNeverAnnounced()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.False(cpdlc.Feed(Reply("1", Up(9))));
        Assert.False(cpdlc.Feed(Reply("1", Up(9), Down(11))));
    }

    [Fact]
    public void MessagesAlreadyThereWhenBlindAssistStartsAreNotAnnounced()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.False(cpdlc.Feed(Reply("1", Up(9), Up(13))));
        Assert.True(cpdlc.Feed(Reply("1", Up(9), Up(13), Up(14))));
    }

    [Fact]
    public void TwoArrivingTogetherAreOneNotice()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.False(cpdlc.Feed(Reply("1")));
        Assert.True(cpdlc.Feed(Reply("1", Up(13), Up(14))));
        Assert.False(cpdlc.Feed(Reply("1", Up(13), Up(14))));
    }

    [Fact]
    public void ANewAgentSessionIsABaselineAgain()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.False(cpdlc.Feed(Reply("1")));
        // The avionics reloaded: the ids start again, and what is there now was not just received.
        Assert.False(cpdlc.Feed(Reply("2", Up(1))));
        Assert.True(cpdlc.Feed(Reply("2", Up(1), Up(2))));
    }

    [Fact]
    public void AnUnreadableReplyChangesNothingAndTheMessageIsAnnouncedAfter()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.False(cpdlc.Feed(Reply("1")));
        Assert.False(cpdlc.Feed(""));
        Assert.False(cpdlc.Feed("{\"ok\":false,\"error\":\"no wtg3000-mfd\"}"));
        Assert.False(cpdlc.Feed("not json"));
        Assert.True(cpdlc.Feed(Reply("1", Up(9))));
    }

    [Fact]
    public void AResetMakesTheNextReadingABaseline()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.False(cpdlc.Feed(Reply("1")));
        cpdlc.Reset();
        Assert.False(cpdlc.Feed(Reply("1", Up(9))));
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
