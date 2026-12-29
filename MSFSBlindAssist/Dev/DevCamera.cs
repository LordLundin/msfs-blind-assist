using System.Globalization;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// The developer server's camera: read the view, move it, and put the pilot's view back.
/// The view found before the first move is kept as home until a restore lands on it, so any
/// number of moves still return to where the pilot was.
///
/// Every move writes the type before the index, each only once the last one is seen to hold
/// (see <see cref="InstrumentViewSwitcher.RestoreAsync"/> for why), and tries the index
/// waypoints in <see cref="WriteAndConfirmAsync"/> until the type write lands. Runs on the UI thread
/// (SimConnect calls stay there); the waits are awaits, so the UI keeps running.
/// </summary>
internal sealed class DevCamera
{
    private const int ReadTimeoutMs = InstrumentViewSwitcher.DefaultReadTimeoutMs;
    private const int VerifyCapMs = InstrumentViewSwitcher.DefaultVerifyCapMs;
    private const int PollStepMs = InstrumentViewSwitcher.DefaultPollStepMs;

    private CameraViewReading? _home;

    public async Task<string> ReadAsync(ICameraViewIo camera)
    {
        var now = await camera.ReadAsync(ReadTimeoutMs);
        return Describe(now) + (_home is { } h ? "\nhome (restore=1 goes back to it): " + Describe(h) : "");
    }

    public async Task<string> MoveAsync(ICameraViewIo camera, int viewType, int viewIndex)
    {
        if (_home == null)
        {
            var before = await camera.ReadAsync(ReadTimeoutMs) ?? await camera.ReadAsync(ReadTimeoutMs);
            if (before == null) return "error: could not read the camera first, so nothing was moved (no way back)";
            _home = before;
        }
        var (held, now) = await WriteAndConfirmAsync(camera, viewType, viewIndex);
        return (held ? "moved: " : "did not hold: ") + Describe(now) + "\nhome: " + Describe(_home);
    }

    public async Task<string> RestoreAsync(ICameraViewIo camera)
    {
        if (_home is not { } home) return "nothing to restore: the dev server has not moved the camera";
        var (held, now) = await WriteAndConfirmAsync(camera, home.ViewType, home.ViewIndex);
        if (!held) return "error: did not return home; now " + Describe(now) + ", home " + Describe(home) + " (kept; try again)";
        _home = null;
        return "restored: " + Describe(now);
    }

    /// <summary>
    /// Each write waits for the read-back to show it (and the hold-confirm settle) before the
    /// next goes out, instead of a fixed gap: measured 2026-12-12 on the Fenix in MSFS 2020 with
    /// the sim minimized, the restore's 250 ms gap left the type write refused (2/1 instead of
    /// 1/1), while the same writes 500 ms apart, or the type write alone, landed. A minimized sim
    /// draws frames slowly, so "a frame apart" has to be seen, not assumed.
    /// </summary>
    private static async Task<(bool Held, CameraViewReading? Now)> WriteAndConfirmAsync(ICameraViewIo camera, int viewType, int viewIndex)
    {
        CameraViewReading? now = await camera.ReadAsync(ReadTimeoutMs);
        if (now is { } start && start.IsAt(viewType, viewIndex)) return (true, now);

        if (now is not { } cur || cur.ViewType != viewType)
        {
            // Which index lets the type write through differs by aircraft and sim: the PMDG 737
            // (2024) refuses it on a high index and takes it on 0; the Fenix (2020, measured
            // 2026-12-12) refused it on 0 every time after this route had entered instrument view 0,
            // and took it on 1 or 3 (the display reads' own restore, entered their way, landed from
            // 0 in the same session, so the trigger is not known). So: as the camera stands, then
            // on the target index, then 0, then 1, until the type lands.
            int?[] waypoints = [null, viewIndex, InstrumentViewSwitcher.NeutralViewIndex, 1];
            bool landed = false;
            foreach (int? wp in waypoints.Distinct())
            {
                if (wp is int w && (now is not { } c || c.ViewIndex != w))
                {
                    camera.SetViewIndex(w);
                    now = await WaitForAsync(camera, r => r.ViewIndex == w) ?? now;
                }
                if (!camera.SetViewType(viewType)) return (false, await camera.ReadAsync(ReadTimeoutMs));
                now = await WaitForAsync(camera, r => r.ViewType == viewType) ?? now;
                if (now is { } t && t.ViewType == viewType) { landed = true; break; }
            }
            if (!landed) return (false, now);
        }
        camera.SetViewIndex(viewIndex);
        now = await WaitForAsync(camera, r => r.IsAt(viewType, viewIndex)) ?? now;
        return (now is { } h && h.IsAt(viewType, viewIndex), now);
    }

    /// <summary>
    /// Polls until a reading matches, then settles and reads again: a refused write reads back as
    /// success for a moment, so only a match that still holds counts. Returns the last reading.
    /// </summary>
    private static async Task<CameraViewReading?> WaitForAsync(ICameraViewIo camera, Func<CameraViewReading, bool> isThere)
    {
        long started = Environment.TickCount64;
        CameraViewReading? now = null;
        while (Environment.TickCount64 - started < VerifyCapMs)
        {
            now = await camera.ReadAsync(ReadTimeoutMs) ?? now;
            if (now is { } r && isThere(r))
            {
                await Task.Delay(InstrumentViewSwitcher.DefaultHoldConfirmMs);
                return await camera.ReadAsync(ReadTimeoutMs) ?? now;
            }
            await Task.Delay(PollStepMs);
        }
        return now;
    }

    private static string Describe(CameraViewReading? r) => r is { } v
        ? string.Create(CultureInfo.InvariantCulture, $"state {v.State} type {v.ViewType} index {v.ViewIndex}")
        : "camera not readable";
}
