using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Citation's CPDLC message call, from the MFD agent's cpdlc() reply. The messages are San Juan's on the
/// TJSJ to TFFR flight of 2026-12-17.
/// </summary>
public class C680CpdlcMessagesTests
{
    private const long Repeat = C680CpdlcMessages.RepeatMs;

    private static string Reply(string session, int waiting, params string[] messages)
        => "{\"ok\":true,\"session\":\"" + session + "\",\"waiting\":" + waiting + ",\"messages\":[" + string.Join(",", messages) + "]}";

    private static string Up(int id) => "{\"id\":" + id + ",\"uplink\":true}";

    private static string Down(int id) => "{\"id\":" + id + ",\"uplink\":false}";

    [Fact]
    public void AWaitingMessageIsSaidOnArrivalAndAgainUntilItIsDealtWith()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Null(cpdlc.Feed(Reply("1", 0), 0));                                  // nothing there: a silent baseline
        Assert.Equal("CPDLC message", cpdlc.Feed(Reply("1", 1, Up(9)), 1000));
        Assert.Null(cpdlc.Feed(Reply("1", 1, Up(9)), 2000));
        Assert.Null(cpdlc.Feed(Reply("1", 1, Up(9)), 1000 + Repeat - 1));
        Assert.Equal("CPDLC message waiting", cpdlc.Feed(Reply("1", 1, Up(9)), 1000 + Repeat));
        Assert.Null(cpdlc.Feed(Reply("1", 1, Up(9)), 1000 + Repeat + 1000));
        Assert.Equal("CPDLC message waiting", cpdlc.Feed(Reply("1", 1, Up(9)), 1000 + 2 * Repeat));
        // Answered: the button stops flashing, and so does the reminder.
        Assert.Null(cpdlc.Feed(Reply("1", 0, Up(9), Down(11)), 1000 + 3 * Repeat));
        Assert.Null(cpdlc.Feed(Reply("1", 0, Up(9), Down(11)), 1000 + 9 * Repeat));
    }

    [Fact]
    public void AMessageThatNeedsNothingMoreIsSaidOnce()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Null(cpdlc.Feed(Reply("1", 0), 0));
        Assert.Equal("CPDLC message", cpdlc.Feed(Reply("1", 0, Up(9)), 1000));
        Assert.Null(cpdlc.Feed(Reply("1", 0, Up(9)), 1000 + 5 * Repeat));
    }

    [Fact]
    public void ThePilotsOwnAnswerIsNeverAnnounced()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Null(cpdlc.Feed(Reply("1", 0, Up(9)), 0));
        Assert.Null(cpdlc.Feed(Reply("1", 0, Up(9), Down(11)), 1000));
    }

    [Fact]
    public void AMessageAlreadyWaitingWhenBlindAssistStartsIsSaidAsWaiting()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Equal("CPDLC message waiting", cpdlc.Feed(Reply("1", 1, Up(9), Up(13)), 0));
        Assert.Null(cpdlc.Feed(Reply("1", 1, Up(9), Up(13)), 1000));
        Assert.Equal("CPDLC message waiting", cpdlc.Feed(Reply("1", 1, Up(9), Up(13)), Repeat));
    }

    [Fact]
    public void MessagesAlreadyDealtWithWhenBlindAssistStartsAreNotSaid()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Null(cpdlc.Feed(Reply("1", 0, Up(9), Up(13)), 0));
        Assert.Equal("CPDLC message", cpdlc.Feed(Reply("1", 1, Up(9), Up(13), Up(14)), 1000));
    }

    [Fact]
    public void ASecondMessageArrivingWhileOneWaitsIsSaidAtOnceAndRestartsTheWait()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Null(cpdlc.Feed(Reply("1", 0), 0));
        Assert.Equal("CPDLC message", cpdlc.Feed(Reply("1", 1, Up(13)), 1000));
        Assert.Equal("CPDLC message", cpdlc.Feed(Reply("1", 2, Up(13), Up(14)), 20_000));
        Assert.Null(cpdlc.Feed(Reply("1", 2, Up(13), Up(14)), 1000 + Repeat));
        Assert.Equal("CPDLC message waiting", cpdlc.Feed(Reply("1", 2, Up(13), Up(14)), 20_000 + Repeat));
    }

    [Fact]
    public void ANewAgentSessionIsABaselineAgain()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Null(cpdlc.Feed(Reply("1", 0), 0));
        // The avionics reloaded: the ids start again, and what is there now was not just received.
        Assert.Null(cpdlc.Feed(Reply("2", 0, Up(1)), 1000));
        Assert.Equal("CPDLC message", cpdlc.Feed(Reply("2", 1, Up(1), Up(2)), 2000));
    }

    [Fact]
    public void AnUnreadableReplyChangesNothingAndTheMessageIsAnnouncedAfter()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Null(cpdlc.Feed(Reply("1", 0), 0));
        Assert.Null(cpdlc.Feed("", 1000));
        Assert.Null(cpdlc.Feed("{\"ok\":false,\"error\":\"no wtg3000-mfd\"}", 2000));
        Assert.Null(cpdlc.Feed("not json", 3000));
        Assert.Equal("CPDLC message", cpdlc.Feed(Reply("1", 1, Up(9)), 4000));
    }

    [Fact]
    public void AResetMakesTheNextReadingABaseline()
    {
        var cpdlc = new C680CpdlcMessages();
        Assert.Null(cpdlc.Feed(Reply("1", 0), 0));
        cpdlc.Reset();
        Assert.Null(cpdlc.Feed(Reply("1", 0, Up(9)), 1000));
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
