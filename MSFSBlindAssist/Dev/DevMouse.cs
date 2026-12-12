using System.Globalization;
using System.Runtime.InteropServices;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// The developer server's mouse: click, double-click, right-click, hold, drag and scroll at a
/// point in the simulator window, in the pixels of a <c>/screenshot</c> picture (window frame
/// included).
///
/// The sim ignores mouse messages posted to its window (measured 2026-12-12, MSFS 2020), so this
/// is real input: it moves the one real pointer and brings the sim to the front. Safety checks,
/// not usage rules: before every button or wheel event the sim must be the foreground window
/// and the pointer over it, or nothing more is sent. Afterwards the pointer goes back where it
/// was and the window that had focus gets it back. Runs on a pool thread, never the UI thread.
/// </summary>
internal static class DevMouse
{
    public static string Act(IntPtr sim, string action, int x, int y, int? x2, int? y2, int wheel, int holdMs)
    {
        if (sim == IntPtr.Zero) return "error: the simulator is not running";

        IntPtr previousDpi = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        IntPtr previousFocus = GetForegroundWindow();
        GetCursorPos(out POINT previousCursor);
        try
        {
            if (IsIconic(sim)) { ShowWindow(sim, SW_RESTORE); Thread.Sleep(500); }
            if (!BringToFront(sim)) return "error: could not bring the simulator to the front; nothing was clicked";
            if (!GetWindowRect(sim, out RECT rect)) return "error: could not read the simulator window";

            POINT At(int px, int py) => new() { X = rect.Left + px, Y = rect.Top + py };
            var p = At(x, y);
            if (p.X < rect.Left || p.X >= rect.Right || p.Y < rect.Top || p.Y >= rect.Bottom)
                return string.Create(CultureInfo.InvariantCulture, $"error: {x},{y} is outside the {rect.Right - rect.Left}x{rect.Bottom - rect.Top} window");

            if (!MoveTo(sim, p)) return "error: the pointer is not over the simulator; nothing was clicked";
            switch (action)
            {
                case "move": break;
                case "click": Button(sim, MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP, 60); break;
                case "right": Button(sim, MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP, 60); break;
                case "double":
                    Button(sim, MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP, 40);
                    Thread.Sleep(80);
                    Button(sim, MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP, 40);
                    break;
                case "hold": Button(sim, MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP, Math.Clamp(holdMs, 50, 10000)); break;
                case "wheel":
                    for (int i = 0; i < Math.Abs(wheel); i++)
                    {
                        if (!Safe(sim)) return "error: the simulator lost the front; stopped";
                        Send(MOUSEEVENTF_WHEEL, Math.Sign(wheel) * 120);
                        Thread.Sleep(60);
                    }
                    break;
                case "drag":
                case "rdrag":
                    if (x2 is not int ex || y2 is not int ey) return "error: drag needs x2= and y2=";
                    bool right = action == "rdrag";
                    if (!Safe(sim)) return "error: the simulator lost the front; nothing was pressed";
                    Send(right ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN);
                    try
                    {
                        // Relative moves, not SetCursorPos jumps: the sim reads raw mouse input,
                        // which sees only movement (a jump left the camera unturned, 2026-12-12).
                        var end = At(ex, ey);
                        const int steps = 20;
                        int sentX = 0, sentY = 0;
                        for (int i = 1; i <= steps; i++)
                        {
                            int toX = (end.X - p.X) * i / steps, toY = (end.Y - p.Y) * i / steps;
                            Send(MOUSEEVENTF_MOVE, 0, toX - sentX, toY - sentY);
                            sentX = toX; sentY = toY;
                            Thread.Sleep(20);
                        }
                    }
                    finally { Send(right ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_LEFTUP); }
                    break;
                default:
                    return "error: do= must be move, click, double, right, hold, wheel, drag or rdrag";
            }
            Thread.Sleep(100);
            // With no foreground window before (Windows reports none while it switches), there is
            // nothing to give focus back to, and the sim keeps it: say so (seen 2026-12-12).
            string focus = previousFocus == IntPtr.Zero ? "no window had focus before, so the sim keeps it"
                : previousFocus == sim ? "the sim had focus before and keeps it" : "focus put back";
            return string.Create(CultureInfo.InvariantCulture, $"{action} at {x},{y} done; pointer put back, {focus}");
        }
        catch (InvalidOperationException ex)
        {
            return "error: " + ex.Message;
        }
        finally
        {
            SetCursorPos(previousCursor.X, previousCursor.Y);
            if (previousFocus != IntPtr.Zero && previousFocus != sim) BringToFront(previousFocus);
            if (previousDpi != IntPtr.Zero) SetThreadDpiAwarenessContext(previousDpi);
        }
    }

    /// <summary>The sim is in front and the pointer's top-level window is the sim.</summary>
    private static bool Safe(IntPtr sim)
    {
        if (GetForegroundWindow() != sim) return false;
        GetCursorPos(out POINT c);
        return GetAncestor(WindowFromPoint(c), GA_ROOT) == sim;
    }

    private static bool MoveTo(IntPtr sim, POINT p)
    {
        SetCursorPos(p.X, p.Y);
        Send(MOUSEEVENTF_MOVE); // a relative move of 0 so the sim's raw input sees the pointer arrive
        Thread.Sleep(80);
        return Safe(sim);
    }

    private static void Button(IntPtr sim, uint down, uint up, int holdMs)
    {
        if (!Safe(sim)) throw new InvalidOperationException("the simulator lost the front or the pointer left it; nothing was pressed");
        Send(down);
        try { Thread.Sleep(holdMs); }
        finally { Send(up); }
    }

    /// <summary>
    /// Windows lets a background process take the foreground only in some cases. Joining the
    /// current foreground thread's input for the call is allowed and sends no key (an Alt tap,
    /// the other usual trick, can open the menu bar of the window the pilot is in). Verified by
    /// reading the foreground back.
    /// </summary>
    private static bool BringToFront(IntPtr hwnd)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == hwnd) return true;
            uint me = GetCurrentThreadId();
            uint fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out _);
            bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            try
            {
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            finally
            {
                if (attached) AttachThreadInput(me, fgThread, false);
            }
            Thread.Sleep(150);
        }
        return GetForegroundWindow() == hwnd;
    }

    private static void Send(uint flags, int data = 0, int dx = 0, int dy = 0)
    {
        var input = new INPUT { type = INPUT_MOUSE, mi = new MOUSEINPUT { dwFlags = flags, mouseData = data, dx = dx, dy = dy } };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    // ---- Win32 ------------------------------------------------------------------------------

    private const uint INPUT_MOUSE = 0;
    private const uint MOUSEEVENTF_MOVE = 0x0001, MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010, MOUSEEVENTF_WHEEL = 0x0800;
    private const int SW_RESTORE = 9;
    private const uint GA_ROOT = 2;
    private static readonly IntPtr PerMonitorAwareV2 = (IntPtr)(-4);

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public int mouseData; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    // The union's largest member is MOUSEINPUT, so INPUT is laid out with it alone.
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public MOUSEINPUT mi; }

    [DllImport("user32.dll")] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
}
