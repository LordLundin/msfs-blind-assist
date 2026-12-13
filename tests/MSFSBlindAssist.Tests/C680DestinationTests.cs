using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>Output D against the MFD agent's dest() replies measured in flight, 2026-09-15 (EGNX-EBBR, off route over Cork).</summary>
public class C680DestinationTests
{
    [Fact]
    public void ALivePlanSpeaksTheFmsDistanceAndBothTimes()
    {
        const string json = "{\"ok\":true,\"plan\":true,\"dest\":\"EBBR\",\"remainingNm\":539.47,\"nextNm\":404.9,\"next\":\"ITVIP\"}";
        Assert.Equal("Destination EBBR, 539 miles, 1 hour 13 minutes", C680Destination.Compose(json, 4386));
        Assert.Equal("ITVIP", C680Destination.ActiveLegName(json));
    }

    [Fact]
    public void APlanWithNoAvionicsDistanceNeverInventsOne()
        => Assert.Equal("Destination distance not available from the MFD",
            C680Destination.Compose("{\"ok\":true,\"plan\":true,\"dest\":\"KJFK\",\"remainingNm\":null,\"next\":\"DAAVE\"}", 4386));

    [Fact]
    public void NoPlanSaysSo()
        => Assert.Equal("No active flight plan", C680Destination.Compose("{\"ok\":true,\"plan\":false}", null));

    [Fact]
    public void AnUnreadableMfdNeverInventsADistance()
    {
        Assert.Equal("Destination distance not available from the MFD", C680Destination.Compose("", 4386));
        Assert.Equal("Destination distance not available from the MFD", C680Destination.Compose("{not json", null));
        Assert.Equal("", C680Destination.ActiveLegName(""));
        Assert.Equal("", C680Destination.ActiveLegName("{\"ok\":true,\"plan\":false}"));
    }

    [Fact]
    public void ThePlanFlagIsTheFmsOwnAnswerAndUnknownWhenTheMfdIsUnreadable()
    {
        Assert.True(C680Destination.HasPlan("{\"ok\":true,\"plan\":true,\"dest\":\"ESSA\",\"remainingNm\":null,\"nextNm\":21}"));
        Assert.False(C680Destination.HasPlan("{\"ok\":true,\"plan\":false}"));
        Assert.Null(C680Destination.HasPlan(""));
        Assert.Null(C680Destination.HasPlan("{not json"));
        Assert.Null(C680Destination.HasPlan("{\"ok\":false,\"error\":\"TypeError\"}"));
    }

    [Fact]
    public void TimesReadAsWords()
    {
        Assert.Equal("time not available", C680Destination.Hm(0));
        Assert.Equal("time not available", C680Destination.Hm(null));
        Assert.Equal("2 hours 5 minutes", C680Destination.Hm(7500));
        Assert.Equal("59 minutes", C680Destination.Hm(3540));
    }
}
