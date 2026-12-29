using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.SimConnect;

/// <summary>
/// Per-request waiters behind <see cref="SimConnectManager.ReadCameraViewAsync"/>: every camera
/// read is issued under its OWN request id, taken from a small rotating range, and only the
/// answer to that id completes it.
///
/// The first version shared one waiter — and one request id, REQUEST_CAMERA_VIEW — between every
/// read and protected only the "nobody is waiting" case: a read that timed out left its request
/// on the wire, and when the late answer arrived it completed the NEXT read with the camera as it
/// was before that read's switch. The AI display read then said it could not switch after a
/// switch that worked, or took a stale AlreadyThere, skipped the write and captured the wrong
/// display. Same rule as <see cref="FreshReadWaiters"/>, which does this for variable reads.
///
/// A rotating RANGE rather than FreshReadWaiters' ever-increasing ids because the answer is the
/// three-double CameraViewData and the dispatcher sends every id at or above
/// INDIVIDUAL_VARIABLE_BASE (1000) to the single-value path — so the camera ids live below it,
/// where only a small free block exists (pinned by CameraReadWaitersTests). An id comes round
/// again only after every other id in the range has been handed out, and never while a read is
/// still waiting on it. Reusing an ANSWERED id is safe: its one answer has been consumed.
/// Reusing an ABANDONED one is the residual: its late answer would complete the new read only if
/// it were still on its way back eight reads later — a request SimConnect has not yet answered is
/// simply replaced by the re-issue under the same id.
///
/// The mechanics live in <see cref="RequestIdRangeWaiters{T}"/>, shared with the developer
/// server's unit reads (<see cref="SimConnectManager.ReadInUnitAsync"/>).
/// </summary>
internal sealed class CameraReadWaiters : RequestIdRangeWaiters<CameraViewReading>
{
    /// <param name="firstRequestId">The first id of the range.</param>
    /// <param name="count">How many ids the range holds, counting up from <paramref name="firstRequestId"/>.</param>
    public CameraReadWaiters(int firstRequestId, int count) : base(firstRequestId, count)
    {
    }
}
