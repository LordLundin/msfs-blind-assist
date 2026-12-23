using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Utils;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Dev;

/// <summary>What the developer server needs from the running app. MainForm implements it.</summary>
internal interface IDevHost
{
    /// <summary>The UI thread's control, used to marshal every UI and app-state call.</summary>
    Control Ui { get; }

    /// <summary>A few lines on the app's state: aircraft, connection, version.</summary>
    string DescribeState();

    /// <summary>The current aircraft's variables, by key.</summary>
    IReadOnlyDictionary<string, SimConnect.SimVarDefinition> Variables { get; }

    double? CachedValue(string key);

    /// <summary>Force-reads a variable and completes on the sim's answer; null when none came within the time.</summary>
    Task<double?> ReadFreshAsync(string key, int timeoutMs);

    /// <summary>What a panel's status row shows for this value (the definition's display override and all), or null with no aircraft.</summary>
    string? PanelText(string key, SimConnect.SimVarDefinition def, double value);

    /// <summary>The display panels whose status list includes this variable.</summary>
    IReadOnlyList<string> PanelsShowing(string key);

    /// <summary>Does what showing a display panel does (OnDisplayPanelShown); an error text, or null when done.</summary>
    string? ShowDisplayPanel(string panel);

    /// <summary>Reads a SimVar or L:var (an L: name) in a unit, once; null when no answer came.</summary>
    Task<double?> ReadInUnitAsync(string simVarName, string unit, int timeoutMs);

    /// <summary>Writes an L:var (an L: name) in a unit; an error text, or null when sent.</summary>
    string? WriteLVar(string lvarName, double value, string unit, DevLVarWrite via);

    /// <summary>Runs a hotkey action exactly as if its key had been pressed.</summary>
    void TriggerHotkey(HotkeyAction action);

    /// <summary>The object scripts sent to /eval see as their globals.</summary>
    object EvalGlobals { get; }

    /// <summary>
    /// Why a /ui action sent now would be lost (a panel still opening), or null when ready.
    /// Read on the UI thread.
    /// </summary>
    string? UiNotReady { get; }

    /// <summary>The simulator camera, or null with no SimConnect connection.</summary>
    Services.ICameraViewIo? Camera { get; }
}

/// <summary>
/// The developer server: a loopback HTTP endpoint through which a developer, or Claude, can
/// read what the app says, inspect and drive its windows, read variables, fire hotkeys and run
/// C# against the live app. It exists ONLY in a Debug build, where it starts with the app unless
/// <c>MSFSBA_DEV=0</c> is set. Every request but <c>/health</c> needs the token written to the dev
/// folder at start.
/// Full guide: docs/dev-server.md.
/// </summary>
internal sealed class DevServer
{
    public const string EnableEnv = "MSFSBA_DEV";
    public const string PortEnv = "MSFSBA_DEV_PORT";
    public const string QuietEnv = "MSFSBA_DEV_QUIET";
    public const int DefaultPort = 8790;
    public const string TokenFile = "devserver.token";
    public const string PortFile = "devserver.port";

    /// <summary>The speech file's channel name: <c>dev_speech.log</c> in the logs folder ([CORE-14], [CORE-15]).</summary>
    public const string SpeechChannel = "dev_speech";

    private static DevServer? _instance;

    // Every spoken line also goes to a file, so a long flight's speech is there afterwards
    // whether or not anyone polled /speech; the log writer rotates it like every other log.
    private static readonly LogChannel SpeechFile = Log.Channel(SpeechChannel);

    private readonly IDevHost _host;
    private readonly DevSpeechLog _speech = new(sink: SpeechFile.Info);
    private readonly string _token;
    private readonly DevEval _eval;
    private readonly DevCamera _camera = new();
    private readonly DevVars _vars;
    private DevHttpServer? _http;

    private DevServer(IDevHost host)
    {
        _host = host;
        _vars = new DevVars(host);
        _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        _eval = new DevEval(host);
    }

    /// <summary>True once the server has started (a Debug build without MSFSBA_DEV=0).</summary>
    public static bool IsRunning => _instance != null;

    /// <summary>%APPDATA%\MSFSBlindAssist\dev, beside the logs folder.</summary>
    public static string Folder => Path.Combine(Path.GetDirectoryName(AppLogs.Dir)!, "dev");

    /// <summary>
    /// Starts the server in a Debug build unless MSFSBA_DEV=0; in a Release build does
    /// nothing at all. Never throws: a failure is logged and the app runs as normal.
    /// </summary>
    public static void TryStart(IDevHost host)
    {
#if DEBUG
        try
        {
            // On in every Debug build; MSFSBA_DEV=0 keeps it off for one run.
            if (Environment.GetEnvironmentVariable(EnableEnv) == "0" || _instance != null) return;

            int port = DefaultPort;
            if (int.TryParse(Environment.GetEnvironmentVariable(PortEnv), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && p > 0)
                port = p;

            var server = new DevServer(host);
            server._http = new DevHttpServer(port, server.Handle);
            server._http.Start();

            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, TokenFile), server._token);
            File.WriteAllText(Path.Combine(Folder, PortFile), server._http.Port.ToString(CultureInfo.InvariantCulture));

            // Line indexes start at 0 with every start: the marker says where one run's begin.
            SpeechFile.Info($"---- developer server started, pid {Environment.ProcessId}, version {Services.AppVersion.DisplayString}; line indexes start at 0 ----");
            DevSpeechTap.Observer = (kind, text) => server._speech.Add(kind, text, DateTime.Now);
            // A driver that launches the app itself can start it quiet, so it does not talk
            // over the person at the keyboard; /quiet?on=0 turns speech back on.
            if (Environment.GetEnvironmentVariable(QuietEnv) == "1") DevSpeechTap.Muted = true;
            _instance = server;
            Log.Info("DevServer", $"Developer server on http://127.0.0.1:{server._http.Port}; token in {Folder}");
        }
        catch (Exception ex)
        {
            Log.Warn("DevServer", $"Developer server failed to start: {ex.Message}");
        }
#endif
    }

    public static void Stop()
    {
        var s = _instance;
        if (s == null) return;
        _instance = null;
        DevSpeechTap.Observer = null;
        DevSpeechTap.Muted = false;
        s._http?.Stop();
        try { File.Delete(Path.Combine(Folder, TokenFile)); } catch { }
    }

    // ---- dispatch ----------------------------------------------------------------------------

    private DevResponse Handle(DevRequest r)
    {
        bool open = r.Path.Equals("/health", StringComparison.OrdinalIgnoreCase);
        if (DevAccess.Check(r, _token, tokenRequired: !open) is { } refused) return refused;

        switch (r.Path.ToLowerInvariant())
        {
            case "/health": return DevResponse.Ok($"ok pid={Environment.ProcessId} version={Services.AppVersion.DisplayString}");
            case "/": case "/help": return DevResponse.Ok(Help);
            case "/speech": return Speech(r);
            case "/quiet": return Quiet(r);
            case "/state": return OnUi(() => _host.DescribeState());
            case "/forms": return OnUi(DevFormInspector.DescribeForms);
            case "/form": return OnUi(() => WithForm(r, f => DevFormInspector.DescribeForm(f, r.Flag("hidden"), r.Flag("items"))));
            case "/focus": return OnUi(() => WithForm(r, f => DevFormInspector.Focused(f) is { } c
                ? f.GetType().Name + ": " + DevFormInspector.DescribeOne(c, r.Flag("items")) : f.GetType().Name + ": nothing focused"));
            case "/msaa": return Msaa(r);
            case "/ui": return Ui(r);
            case "/vars": return OnUi(() => _vars.List(r));
            case "/var": return OnUiAsync(() => _vars.OneAsync(r));
            case "/lvar": return OnUiAsync(() => _vars.LVarAsync(r, r.Method.Equals("POST", StringComparison.Ordinal)));
            case "/hotkeys": return DevResponse.Ok(string.Join("\n", Enum.GetNames<HotkeyAction>()
                .Where(n => r.Q("filter") is not { } f || n.Contains(f, StringComparison.OrdinalIgnoreCase))));
            case "/hotkey": return Hotkey(r);
            case "/eval": return Eval(r);
            case "/screenshot": return Screenshot(r);
            case "/camera": return Camera(r);
            case "/mouse": return Mouse(r);
            case "/web": return Web(r);
            default: return DevResponse.Error(404, $"no route {r.Path}; GET /help lists them");
        }
    }

    private const string Help = """
        MSFS Blind Assist developer server. Send the token from the dev folder as X-Dev-Token.
        GET  /health                          liveness (no token needed)
        GET  /speech?since=N&wait=MS          lines the app spoke since cursor N; wait= holds the
                                              request up to MS ms for a new line. Last line: "next N".
                                              Every line is also in logs\dev_speech.log
        POST /quiet?on=1|0                    record speech but do not speak it (off by default)
        GET  /state                           aircraft, connection, version
        GET  /forms                           open windows, by index
        GET  /form?form=F&items=1&hidden=1    a window's controls; * marks the focused one
        GET  /focus?form=F                    the focused control of a window
        GET  /msaa?form=F&control=C&depth=D&max=N&invisible=1
                                              the accessibility tree a screen reader is handed
        POST /ui?form=F&control=C&do=A&value=V
                                              A = focus | click | select | settext | type | key.
                                              Waits (up to 5 s) for a panel still opening; key
                                              and type clear a stale Ctrl/Shift/Alt/Win first
        GET  /vars?filter=S&max=N             variables of the current aircraft: cached value and
                                              what a panel row shows for it
        GET  /var?key=K&refresh=1&wait=MS&panel=P
                                              one variable; refresh asks the sim and waits (up to
                                              MS, default 2000) for the fresh value; panel= first
                                              does what showing display panel P does
        GET  /lvar?name=X&unit=U&wait=MS      read an L:var once, in unit U (default number)
        POST /lvar?name=X&unit=U&value=V&via=calc|def|app
                                              write an L:var in unit U (calc: MobiFlight, the
                                              default; def: data definition; app: the app's
                                              SetLVar), then read it back
        GET  /hotkeys?filter=S                hotkey action names
        POST /hotkey?action=A                 run a hotkey action as if pressed
        POST /eval                            body = C# run in the app (state kept between calls;
                                              ?reset=1 starts over). Globals: Main, Sim, Aircraft,
                                              Announcer, Get(obj,"member"), Call(obj,"method",args)
        GET  /screenshot?x=X&y=Y&w=W&h=H      PNG of the sim window; x/y/w/h crop it, in the
                                              full picture's pixels (window frame included)
        GET  /camera                          camera state, view type and index, and the saved home
        POST /camera?type=T&index=I           move the camera (type 1 pilot views, 2 instrument
                                              views, 3 quickviews); the first move saves home
        POST /camera?restore=1                put the camera back on the saved home
        GET  /web?form=F&control=C&tree=1     a window's web page: the focused element as the screen
                                              reader gets it; tree=1 the page in reading order
        POST /web?form=F&key=K&n=N&shift=1    keys into the page as a keyboard user (Tab, Enter,
        POST /web?form=F&type=TEXT            Space, arrows...); answers the new focus and what BA said.
                                              type=TEXT&key=Enter types, then presses, in one call; a
                                              masked (password) box reads value "" and "masked: holds N"
        POST /mouse?do=A&x=X&y=Y             real mouse in the sim, at screenshot pixels. A = move,
                                              click, double, right, hold (ms=), wheel (n=, minus is
                                              down), drag or rdrag (to x2=,y2=). Takes the real
                                              pointer and the sim's focus, then gives both back
        F =an index from /forms, a type name, part of a title, or "active" (default).
        C = a control's Name, AccessibleName or text, or "focused" (default).
        """;

    // ---- routes ------------------------------------------------------------------------------

    private DevResponse Speech(DevRequest r)
    {
        long since = long.TryParse(r.Q("since"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long s) ? s : 0;
        int wait = int.TryParse(r.Q("wait"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) ? Math.Clamp(w, 0, 30000) : 0;
        var deadline = DateTime.UtcNow.AddMilliseconds(wait);
        while (wait > 0 && _speech.Next <= since && DateTime.UtcNow < deadline)
            Thread.Sleep(50);
        string text = _speech.Render(since, out long next);
        return DevResponse.Ok(text + "next " + next.ToString(CultureInfo.InvariantCulture));
    }

    private static DevResponse Quiet(DevRequest r)
    {
        if (r.Q("on") is { } on) DevSpeechTap.Muted = on is "1" or "true";
        return DevResponse.Ok(DevSpeechTap.Muted ? "quiet: speech is recorded, not spoken" : "quiet off: speech is spoken");
    }

    private DevResponse Msaa(DevRequest r)
    {
        int depth = int.TryParse(r.Q("depth"), out int d) ? Math.Clamp(d, 1, 200) : 60;
        int max = int.TryParse(r.Q("max"), out int m) ? Math.Clamp(m, 1, 20000) : 3000;
        IntPtr hwnd = IntPtr.Zero;
        string? err = null;
        var got = OnUi(() =>
        {
            var form = DevFormInspector.FindForm(r.Q("form"));
            if (form == null) { err = "no such form"; return ""; }
            if (r.Q("control") is { } spec)
            {
                var c = DevFormInspector.FindControl(form, spec);
                if (c == null) { err = "no such control"; return ""; }
                hwnd = c.Handle;
            }
            else hwnd = form.Handle;
            return "";
        });
        if (got.Status != 200) return got;
        if (err != null) return DevResponse.Error(404, err);
        // Walked on the UI thread: the app's own accessibility objects live there, and a
        // walk from another thread would block on it anyway.
        return OnUi(() => DevMsaaWalker.Walk(hwnd, depth, max, r.Flag("invisible")), timeoutMs: 60000);
    }

    private DevResponse Ui(DevRequest r)
    {
        string? action = r.Q("do");
        if (string.IsNullOrEmpty(action)) return DevResponse.Error(400, "do= is required (focus, click, select, settext, type, key)");
        string? value = r.Q("value") ?? (r.Body.Length > 0 ? r.Body : null);
        string? spec = r.Q("control");

        // A panel the main form is still opening would swallow the action (IDevHost.UiNotReady
        // says how), so wait for it, checked and acted on in the SAME UI-thread call, so no new
        // build can start between the check and the action. A panel never ready is an error.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        bool didWait = false;
        while (true)
        {
            string? busy = null;
            var res = OnUi(() =>
            {
                busy = _host.UiNotReady;
                if (busy != null) return "";
                return WithForm(r, f =>
                    DevFormInspector.FindControl(f, spec) is { } c
                        ? DevFormInspector.Act(f, c, action, value)
                        : $"error: no control \"{spec ?? "focused"}\" in {f.GetType().Name} \"{f.Text}\" (matched on Name, AccessibleName or text; GET /form lists them)");
            });
            if (res.Status != 200) return res;
            if (busy == null)
            {
                if (res.Body.StartsWith("error: ", StringComparison.Ordinal)) return DevResponse.Error(404, res.Body[7..].TrimEnd('\n'));
                return didWait ? DevResponse.Ok($"(waited {waited.ElapsedMilliseconds} ms for the panel to finish opening)\n{res.Body}") : res;
            }
            if (waited.ElapsedMilliseconds >= UiReadyTimeoutMs)
                return DevResponse.Error(409, $"nothing done: {busy} (still so after {waited.ElapsedMilliseconds} ms)");
            didWait = true;
            Thread.Sleep(UiPollMs);
        }
    }

    private const int UiPollMs = 25, UiReadyTimeoutMs = 5000;

    private DevResponse Hotkey(DevRequest r)
    {
        string? name = r.Q("action") ?? r.Body.Trim();
        if (string.IsNullOrEmpty(name) || !Enum.TryParse(name, ignoreCase: true, out HotkeyAction action))
            return DevResponse.Error(400, "action= must be a HotkeyAction name (GET /hotkeys lists them)");
        return OnUi(() => { _host.TriggerHotkey(action); return "triggered " + action; });
    }

    private DevResponse Eval(DevRequest r)
    {
        if (!r.Method.Equals("POST", StringComparison.Ordinal)) return DevResponse.Error(400, "POST the C# source as the body");
        if (r.Flag("reset")) _eval.Reset();
        if (string.IsNullOrWhiteSpace(r.Body)) return DevResponse.Ok(r.Flag("reset") ? "reset" : "empty body");
        var task = OnUiAsync(() => _eval.RunAsync(r.Body));
        return task;
    }

    private static DevResponse Screenshot(DevRequest r)
    {
        // The service captures on its own thread with its own timeout; this pool thread just waits.
        var service = new ScreenshotService();
        if (service.IsMsfsWindowMinimized())
        {
            // A minimized window has no picture: restore it without taking focus from the pilot.
            ShowWindowAsync(service.MsfsWindowHandle(), SW_SHOWNOACTIVATE);
            Thread.Sleep(1500);
            if (service.IsMsfsWindowMinimized()) return DevResponse.Error(409, "the simulator window is minimized and did not restore");
        }
        byte[]? png = service.CaptureAsync().GetAwaiter().GetResult();
        if (png == null) return DevResponse.Error(503, "no picture: the simulator window was not found, or the capture timed out");
        if (r.Q("x") == null && r.Q("y") == null && r.Q("w") == null && r.Q("h") == null) return DevResponse.Binary(png, "image/png");

        using var full = new System.Drawing.Bitmap(new MemoryStream(png));
        int x = IntQ(r, "x", 0), y = IntQ(r, "y", 0);
        int w = IntQ(r, "w", full.Width - x), h = IntQ(r, "h", full.Height - y);
        var area = System.Drawing.Rectangle.Intersect(new System.Drawing.Rectangle(x, y, w, h), new System.Drawing.Rectangle(0, 0, full.Width, full.Height));
        if (area.Width <= 0 || area.Height <= 0)
            return DevResponse.Error(400, string.Create(CultureInfo.InvariantCulture, $"the area is outside the {full.Width}x{full.Height} picture"));
        using var part = full.Clone(area, full.PixelFormat);
        using var ms = new MemoryStream();
        part.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        return DevResponse.Binary(ms.ToArray(), "image/png");
    }

    private DevResponse Web(DevRequest r)
    {
        bool post = r.Method.Equals("POST", StringComparison.Ordinal);
        int waitMs = Math.Clamp(IntQ(r, "wait", 300), 0, 10000);
        int modifiers = (r.Flag("alt") ? 1 : 0) | (r.Flag("ctrl") ? 2 : 0) | (r.Flag("shift") ? 8 : 0);
        long since = _speech.Next;
        return OnUiAsync(async () =>
        {
            var form = DevFormInspector.FindForm(r.Q("form"));
            if (form == null) return "error: no such form (GET /forms lists them)";
            var web = DevWeb.Find(form, r.Q("control"));
            if (web == null) return "error: " + form.GetType().Name + " has no web page" + (r.Q("control") is { } c ? $" named \"{c}\"" : "");
            if (!post) return r.Flag("tree") ? await DevWeb.TreeAsync(web, Math.Clamp(IntQ(r, "max", 400), 1, 20000)) : await DevWeb.FocusedAsync(web);

            // Both in one call: the text, then the key (type=…&key=Enter), with nothing in between.
            // A box that takes its text only on Enter drops it when it loses the focus first.
            string? key = r.Q("key"), text = r.Q("type") ?? (r.Body.Length > 0 ? r.Body : null);
            if (key == null && text == null)
                return "error: POST needs key= (with n=, shift=1, ctrl=1, alt=1), type= (or the text as the body), or both (typed first)";
            if (text != null) await DevWeb.TypeAsync(web, text);
            if (key != null)
                for (int i = 0, n = Math.Clamp(IntQ(r, "n", 1), 1, 200); i < n; i++) await DevWeb.KeyAsync(web, key, modifiers);

            await Task.Delay(waitMs);
            string said = _speech.Render(since, out _);
            return await DevWeb.FocusedAsync(web) + (said.Length > 0 ? "\nsaid:\n" + said.TrimEnd('\n') : "");
        });
    }

    private const int SW_SHOWNOACTIVATE = 4;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);

    private static DevResponse Mouse(DevRequest r)
    {
        if (!r.Method.Equals("POST", StringComparison.Ordinal)) return DevResponse.Error(400, "POST /mouse?do=A&x=X&y=Y");
        if (r.Q("x") == null || r.Q("y") == null) return DevResponse.Error(400, "x= and y= are required (pixels of a /screenshot picture)");
        int? x2 = r.Q("x2") != null ? IntQ(r, "x2", 0) : null;
        int? y2 = r.Q("y2") != null ? IntQ(r, "y2", 0) : null;
        string text = DevMouse.Act(new ScreenshotService().MsfsWindowHandle(), (r.Q("do") ?? "click").ToLowerInvariant(),
            IntQ(r, "x", 0), IntQ(r, "y", 0), x2, y2, IntQ(r, "n", 1), IntQ(r, "ms", 500));
        return text.StartsWith("error: ", StringComparison.Ordinal) ? DevResponse.Error(409, text[7..]) : DevResponse.Ok(text);
    }

    private static int IntQ(DevRequest r, string name, int fallback) =>
        int.TryParse(r.Q(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

    private DevResponse Camera(DevRequest r)
    {
        bool post = r.Method.Equals("POST", StringComparison.Ordinal);
        return OnUiAsync(async () =>
        {
            if (_host.Camera is not { } cam) return "error: not connected to the simulator";
            if (!post) return await _camera.ReadAsync(cam);
            if (r.Flag("restore")) return await _camera.RestoreAsync(cam);
            if (!int.TryParse(r.Q("type"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int type)
                || !int.TryParse(r.Q("index"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index))
                return "error: POST needs type= and index=, or restore=1";
            return await _camera.MoveAsync(cam, type, index);
        });
    }

    // ---- UI thread -------------------------------------------------------------------------

    private static string WithForm(DevRequest r, Func<Form, string> work)
    {
        var form = DevFormInspector.FindForm(r.Q("form"));
        return form == null ? "error: no such form (GET /forms lists them)\n" : work(form);
    }

    /// <summary>
    /// Runs <paramref name="work"/> on the UI thread and waits for it. A UI thread busy for
    /// longer than the timeout gets an error back rather than a hung request; the work still
    /// runs when the thread frees up.
    /// </summary>
    private DevResponse OnUi(Func<string> work, int timeoutMs = 15000) =>
        OnUiAsync(() => Task.FromResult(work()), timeoutMs);

    private DevResponse OnUiAsync(Func<Task<string>> work, int timeoutMs = 30000)
    {
        var ui = _host.Ui;
        if (ui.IsDisposed || !ui.IsHandleCreated) return DevResponse.Error(503, "the app is closing");
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            ui.BeginInvoke(new Action(async () =>
            {
                try { done.TrySetResult(await work()); }
                catch (Exception ex) { done.TrySetException(ex); }
            }));
        }
        catch (InvalidOperationException)
        {
            return DevResponse.Error(503, "the app is closing");
        }
        if (!done.Task.Wait(timeoutMs))
            return DevResponse.Error(504, $"the UI thread did not finish within {timeoutMs} ms (busy, a modal dialog, or a hang)");
        if (done.Task.IsFaulted)
            return DevResponse.Error(500, done.Task.Exception!.InnerException?.ToString() ?? "failed");
        return DevResponse.Ok(done.Task.Result);
    }
}
