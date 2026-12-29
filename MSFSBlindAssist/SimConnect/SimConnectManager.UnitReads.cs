using Microsoft.FlightSimulator.SimConnect;
using static Microsoft.FlightSimulator.SimConnect.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.SimConnect;

/// <summary>
/// A one-shot read of any SimVar or L:var in a unit the caller names, for the developer server's
/// <c>/lvar</c> route: the app's own L:var reads ask for "number", so neither the cache nor
/// <c>/eval</c> shows what the sim converts a value to.
///
/// ONE data definition (<see cref="DATA_DEFINITIONS.DEF_UNIT_READ"/>) is re-filled for each read
/// — never a new definition per call, so the 1000-definition budget ([SIM-1], [SIM-3]) is not
/// touched — and reads run one at a time (<see cref="_unitReadGate"/>), so a read never re-fills
/// the definition under another's request. Each read asks under its own id from the rotating
/// 395-398 range (<see cref="RequestIdRangeWaiters{T}"/>), so the late answer of a read that timed
/// out completes nothing.
/// </summary>
public partial class SimConnectManager
{
    internal const int UnitReadIdCount = 4;
    private readonly RequestIdRangeWaiters<double> _unitReads =
        new((int)DATA_REQUESTS.REQUEST_UNIT_READ, UnitReadIdCount);
    private readonly SemaphoreSlim _unitReadGate = new(1, 1);
    private bool _unitReadDefined;

    /// <summary>
    /// Reads <paramref name="simVarName"/> (a stock SimVar name, or <c>L:NAME</c>) in
    /// <paramref name="units"/> once. Null when not connected, when the request could not be
    /// issued, or when nothing arrives within <paramref name="timeoutMs"/> — a name or unit the sim
    /// does not know gets no answer (SimConnect logs its exception to debug.log) and reads as null.
    /// UI thread only, like every other SimConnect call in this app: await it from there.
    /// </summary>
    internal async Task<double?> ReadInUnitAsync(string simVarName, string units, int timeoutMs)
    {
        await _unitReadGate.WaitAsync();
        try
        {
            if (!IsConnected || simConnect == null) return null;
            var (requestId, answer) = _unitReads.Begin();
            if (requestId == RequestIdRangeWaiters<double>.NoRequestId) return null;

            try
            {
                if (_unitReadDefined) simConnect.ClearDataDefinition(DATA_DEFINITIONS.DEF_UNIT_READ);
                simConnect.AddToDataDefinition(DATA_DEFINITIONS.DEF_UNIT_READ, simVarName, units,
                    SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SIMCONNECT_UNUSED);
                simConnect.RegisterDataDefineStruct<SingleValue>(DATA_DEFINITIONS.DEF_UNIT_READ);
                _unitReadDefined = true;
                simConnect.RequestDataOnSimObject((DATA_REQUESTS)requestId, DATA_DEFINITIONS.DEF_UNIT_READ,
                    SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_PERIOD.ONCE, SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            }
            catch (Exception ex)
            {
                Log.Debug("SimConnect", $"Unit read of {simVarName} ({units}) failed: {ex.Message}");
                _unitReads.Abandon(requestId);
                return null;
            }

            try
            {
                // No ConfigureAwait(false): the caller continues on the UI thread.
                return await answer.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs));
            }
            catch (TimeoutException)
            {
                _unitReads.Abandon(requestId);
                return null;
            }
        }
        finally
        {
            _unitReadGate.Release();
        }
    }

    private void CompleteUnitRead(int requestId, SingleValue data)
    {
        if (!_unitReads.Complete(requestId, data.value))
            Log.Debug("SimConnect", $"Dropped a late unit-read answer (request {requestId}): its read had already given up.");
    }

    /// <summary>
    /// Releases every waiting unit read with null. On a closed connection the definition died
    /// with it, so the next read defines it afresh rather than clearing a definition that is gone.
    /// </summary>
    private void FailUnitReads(bool connectionClosed)
    {
        _unitReads.FailAll();
        if (connectionClosed) _unitReadDefined = false;
    }
}
