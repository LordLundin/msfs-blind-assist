namespace MSFSBlindAssist.SimConnect;

/// <summary>
/// One-shot reads that each go out under their OWN request id, taken from a small rotating range
/// below INDIVIDUAL_VARIABLE_BASE, where only the answer to that id completes the read. A read
/// that times out is abandoned, so its late answer completes nothing — never the next read. Used
/// by the camera reads (<see cref="CameraReadWaiters"/>, whose comment carries the history) and
/// the developer server's unit reads.
///
/// Thread-safe. Completions arrive on the dispatch (UI) thread; continuations run asynchronously
/// so the dispatch never runs the reader's code inline.
/// </summary>
internal class RequestIdRangeWaiters<T> where T : struct
{
    /// <summary>The id <see cref="Begin"/> hands out when every id in the range is still awaited.</summary>
    public const int NoRequestId = -1;

    private readonly object _lock = new();
    private readonly Dictionary<int, TaskCompletionSource<T?>> _pending = new();
    private readonly int _firstRequestId;
    private readonly int _count;
    private int _nextOffset;

    /// <param name="firstRequestId">The first id of the range.</param>
    /// <param name="count">How many ids the range holds, counting up from <paramref name="firstRequestId"/>.</param>
    public RequestIdRangeWaiters(int firstRequestId, int count)
    {
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), count, "The range needs at least one id.");
        _firstRequestId = firstRequestId;
        _count = count;
    }

    /// <summary>True for an id inside the range — the dispatch's test for "this answer is one of these reads".</summary>
    public bool Owns(int requestId) => requestId >= _firstRequestId && requestId < _firstRequestId + _count;

    /// <summary>
    /// Registers a read under the next free id in the range (rotating, skipping any id still
    /// awaited) and returns that id — issue the request under it — and the task its answer
    /// completes. When every id is still awaited: <see cref="NoRequestId"/> and a task already
    /// completed with null, and the caller issues nothing.
    /// </summary>
    public (int RequestId, Task<T?> Result) Begin()
    {
        lock (_lock)
        {
            for (int tried = 0; tried < _count; tried++)
            {
                int requestId = _firstRequestId + _nextOffset;
                _nextOffset = (_nextOffset + 1) % _count;
                if (_pending.ContainsKey(requestId)) continue;

                var tcs = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pending[requestId] = tcs;
                return (requestId, tcs.Task);
            }
        }
        return (NoRequestId, Task.FromResult<T?>(null));
    }

    /// <summary>
    /// Completes the read registered under <paramref name="requestId"/> with
    /// <paramref name="reading"/>. False when no read is waiting on that id — it was abandoned
    /// (timed out, or its request failed), already answered, or never handed out — and the answer
    /// then completes nothing.
    /// </summary>
    public bool Complete(int requestId, T reading)
    {
        TaskCompletionSource<T?>? tcs;
        lock (_lock)
        {
            if (!_pending.Remove(requestId, out tcs)) return false;
        }
        return tcs.TrySetResult(reading);
    }

    /// <summary>
    /// Forgets the read registered under <paramref name="requestId"/> — its caller gave up — and
    /// releases its task with null. Its late answer then completes nothing.
    /// </summary>
    public void Abandon(int requestId)
    {
        TaskCompletionSource<T?>? tcs;
        lock (_lock)
        {
            if (!_pending.Remove(requestId, out tcs)) return;
        }
        tcs.TrySetResult(null);
    }

    /// <summary>Releases every waiting read with null — a disconnect or aircraft switch means no answer is coming.</summary>
    public void FailAll()
    {
        List<TaskCompletionSource<T?>> waiting;
        lock (_lock)
        {
            waiting = new List<TaskCompletionSource<T?>>(_pending.Values);
            _pending.Clear();
        }
        foreach (var tcs in waiting) tcs.TrySetResult(null);
    }
}
