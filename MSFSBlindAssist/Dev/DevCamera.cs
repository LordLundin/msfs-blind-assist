using System.Globalization;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// The developer server's camera: read the view, move it, and put the pilot's view back.
/// The view found before the first move is kept as home until a restore lands on it, so any
/// number of moves still return to where the pilot was.
///
/// Every move uses the order the display reads' restore measured as safe on every aircraft
/// tried (see <see cref="InstrumentViewSwitcher.RestoreAsync"/>): drop the index to
/// <see cref="InstrumentViewSwitcher.NeutralViewIndex"/>, then the type, then the index, each on
/// its own frame, then a read-back that must still hold after a settle. Runs on the UI thread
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

    private static async Task<(bool Held, CameraViewReading? Now)> WriteAndConfirmAsync(ICameraViewIo camera, int viewType, int viewIndex)
    {
        camera.SetViewIndex(InstrumentViewSwitcher.NeutralViewIndex);
        await Task.Delay(InstrumentViewSwitcher.DefaultWriteGapMs);
        if (!camera.SetViewType(viewType)) return (false, await camera.ReadAsync(ReadTimeoutMs));
        await Task.Delay(InstrumentViewSwitcher.DefaultWriteGapMs);
        camera.SetViewIndex(viewIndex);

        // A refused write reads back as success for a moment, so a match must still hold after a settle.
        long started = Environment.TickCount64;
        CameraViewReading? now = null;
        while (Environment.TickCount64 - started < VerifyCapMs)
        {
            now = await camera.ReadAsync(ReadTimeoutMs);
            if (now is { } r && r.IsAt(viewType, viewIndex))
            {
                await Task.Delay(InstrumentViewSwitcher.DefaultHoldConfirmMs);
                now = await camera.ReadAsync(ReadTimeoutMs) ?? now;
                return (now is { } h && h.IsAt(viewType, viewIndex), now);
            }
            await Task.Delay(PollStepMs);
        }
        return (false, now);
    }

    private static string Describe(CameraViewReading? r) => r is { } v
        ? string.Create(CultureInfo.InvariantCulture, $"state {v.State} type {v.ViewType} index {v.ViewIndex}")
        : "camera not readable";
}
