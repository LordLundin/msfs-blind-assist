using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The developer server's unit reads (SimConnectManager.ReadInUnitAsync) answer under their own
/// ids from the rotating 395-398 range: below INDIVIDUAL_VARIABLE_BASE (at or above it the dispatch
/// sends the answer to the variable path) and clear of every other request id, since a reused id
/// REPLACES the request already under it ([SIM-6]).
/// </summary>
public class UnitReadRequestIdTests
{
    [Fact]
    public void The_unit_read_range_is_below_the_individual_base_and_clear_of_every_other_id()
    {
        int first = (int)SimConnectManager.DATA_REQUESTS.REQUEST_UNIT_READ;
        int last = first + SimConnectManager.UnitReadIdCount - 1;
        Assert.True(last < (int)SimConnectManager.DATA_REQUESTS.INDIVIDUAL_VARIABLE_BASE);

        var named = Enum.GetValues<SimConnectManager.DATA_REQUESTS>().Select(v => (int)v).Where(id => id != first);
        Assert.DoesNotContain(named, id => id >= first && id <= last);

        // DATA_DEFINITIONS doubles as a request-id namespace (RequestSingleValue); only the unit
        // read's own definition may sit at the range's base.
        var definitions = Enum.GetValues<SimConnectManager.DATA_DEFINITIONS>().Select(v => (int)v)
            .Where(id => id != (int)SimConnectManager.DATA_DEFINITIONS.DEF_UNIT_READ);
        Assert.DoesNotContain(definitions, id => id >= first && id <= last);
        Assert.Equal(first, (int)SimConnectManager.DATA_DEFINITIONS.DEF_UNIT_READ);

        int[] handNumbered = { 324, 325, 326, 327, 328, 330, 331, 332, 333, 334, 335, 336, 337, 370, 371, 372, 505, 506, 507, 508 };
        Assert.DoesNotContain(handNumbered, id => id >= first && id <= last);

        int camFirst = (int)SimConnectManager.DATA_REQUESTS.REQUEST_CAMERA_VIEW;
        int camLast = camFirst + SimConnectManager.CameraReadIdCount - 1;
        Assert.True(last < camFirst || first > camLast);
    }

    [Fact]
    public async Task An_abandoned_reads_late_answer_completes_nothing()
    {
        var waiters = new RequestIdRangeWaiters<double>(395, 4);
        var (first, firstAnswer) = waiters.Begin();
        waiters.Abandon(first);
        Assert.Null(await firstAnswer);

        var (second, secondAnswer) = waiters.Begin();
        Assert.NotEqual(first, second);
        Assert.False(waiters.Complete(first, 1.0));      // the late answer
        Assert.True(waiters.Complete(second, 2.0));
        Assert.Equal(2.0, await secondAnswer);
    }
}
