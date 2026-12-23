# Developer server

A loopback HTTP server inside the running app, so a developer (or Claude) can check what MSFS Blind Assist does without someone at the keyboard reporting back: what it said, what a window shows, what the screen reader is handed, what a variable reads, and what happens when a hotkey fires. The idea comes from the dev servers in [rashadnaqeeb](https://github.com/rashadnaqeeb)'s game accessibility mods (`VisionNotIncluded`, `NonVisualCalculus`).

It exists **only in a Debug build**, where it starts with the app. A Release build carries neither the server nor the C# compiler `/eval` uses.

## Starting it

1. Build Debug: `dotnet build MSFSBlindAssist.sln -c Debug`. The exe is `MSFSBlindAssist\bin\x64\Debug\net10.0-windows\MSFSBlindAssist.exe`.
2. Start that exe however you like: the server starts with it. Set the environment variable `MSFSBA_DEV=0` to keep it off for one run.
3. On start the server writes `devserver.port` (default 8790, `MSFSBA_DEV_PORT` to change) and a fresh random `devserver.token` into that folder, and logs `Developer server on http://127.0.0.1:8790` to `debug.log`. The token is deleted when the app closes.

`MSFSBA_DEV_QUIET=1` starts it quiet: everything the app says is recorded but not spoken, so a driver that launched the app does not talk over the person at the keyboard. `/quiet?on=0` turns speech back on, and so does the app's Developer menu (shown only while the server runs): its Speech item is the same switch, checked while speech is spoken. Quiet mutes only the app's own announcements; the screen reader still reads focused windows as normal.

The easy way is `tools/devserver.sh` (Git Bash): `launch [--loud]`, `get <route>`, `post <route> [body]`, `eval '<C#>'`, `speech [wait_ms]` (keeps its own cursor), `stop`.

## Security

`/eval` runs any C# inside the app, so the server is locked down even on a developer machine:

- It binds `127.0.0.1` only.
- Every route but `/health` needs the `X-Dev-Token` header with the token from the dev folder. Only a process that can read the user's own `%APPDATA%` can get it.
- A request carrying an `Origin` header is refused, and so is any `Host` that is not loopback. A web page in a browser can send a plain POST to `127.0.0.1` without asking anyone, but it always sends `Origin`, cannot add the token header without a CORS preflight this server never answers, and a DNS-rebinding page arrives with its own host name.

## Routes

`F` is a window: an index from `/forms`, a type name (`TaxiAssistForm`), part of its title, or `active` (the default). `C` is a control inside it: its `Name`, its `AccessibleName`, its text, or `focused` (the default).

| Route | What it does |
| --- | --- |
| `GET /health` | Liveness, process id, version. No token needed. |
| `GET /help` | The route list. |
| `GET /speech?since=N&wait=MS` | Every line the app handed to its announcer since cursor `N`, as `index time kind: text`; the last line is `next N` for the following call. `wait` holds the request (up to 30 s) until a new line arrives. Kinds: `INTERRUPT` (AnnounceImmediate), `say` (Announce, including a queued line as it is spoken), `queue` (put in the queue), `suppressed` (dropped by the announcer's grace period). The server keeps the last 50,000 lines; a cursor older than that gets `# N older line(s) evicted` first. Every line is also appended to `%APPDATA%\MSFSBlindAssist\logs\dev_speech.log` as it is spoken (`index kind: text`, with the log's own date and time), so a flight nobody polled can be read afterwards; each start writes a `developer server started` marker, since indexes begin at 0 again. |
| `POST /quiet?on=1\|0` | Record speech without speaking it, or speak again. |
| `GET /state` | Aircraft, SimConnect and calc-path state, position, announcer and hotkey-mode state. |
| `GET /forms` | Open windows by index, hidden and active ones marked. |
| `GET /form?form=F&items=1&hidden=1` | A window's control tree: type, name, accessible name and role, value (text, selected item and count, checked state…), disabled or hidden, `*` on the focused control. `items=1` lists every item of a list, combo, list view or tree; a list view is read row by row through its indexer, so a virtual one works too (first 2000 rows; a row its owner cannot supply reads `(unreadable: …)`). |
| `GET /focus?form=F` | The focused control of a window. |
| `GET /msaa?form=F&control=C&depth=D&max=N&invisible=1` | The window's MSAA accessibility tree: what a screen reader is handed, as the native proxies (and a WebView2's browser) report it, not as the WinForms objects hold it. Use it for reading order, labels and the flyPad/EFB pages. |
| `POST /ui?form=F&control=C&do=A&value=V` | Acts on a control the way a user would, so the app's own handlers run. `focus`; `click` (buttons, checkboxes); `select` (combo, list, tab, numeric box, slider; `value` is item text or an index — a combo also gets `SelectionChangeCommitted`, which the panel combos act on); `settext`; `type` (characters, as typed); `key` (one key without modifiers, by its `Keys` name: `Enter`, `Escape`, `Down`, `F2`…). While the main window is still opening a panel (the panel-list debounce, then the build), the action waits for it, up to 5 s, and the answer starts `(waited N ms …)`; a panel not ready by then is a 409 and nothing is done. A control that matches nothing is a 404 naming the control and window it looked in. |
| `GET /vars?filter=S&max=N` | The current aircraft's variables: cached value and `shows "…"`, the text a panel's status row shows for it (the same formatter: display override, ARINC decode, value descriptions, "not set", numeric format). |
| `GET /var?key=K&refresh=1&wait=MS&panel=P` | One variable in detail: value, what a panel row shows, the display panels listing it, sim name, type, units. `refresh` force-reads it through `ReadFreshAsync` and waits for the sim's answer (up to `wait`, default 2000 ms, at most 10000), without blocking the UI thread; the refresh line gives the fresh value and how long it took, or says plainly that no answer came and the value shown is the old cached one. `panel` first does what showing display panel `P` does (`OnDisplayPanelShown`): an override that reads sibling variables through the definition's panel handle (`_displaySim`) reads nothing until then, and the call also force-reads those siblings, so pair it with `refresh=1`. |
| `GET /lvar?name=X&unit=U&wait=MS` | Reads an L:var once in unit `U` (default `number`), as the sim converts it; `X` with or without `L:` (`L:1:X` is kept as written, a different variable). One reused data definition, never a new one per call. No answer within `wait` means not connected, or a name or unit the sim does not know (debug.log has the SimConnect exception). A stock SimVar is asked for as `A:NAME` (`A:PLANE ALTITUDE`); without a prefix every name is an L:var. |
| `POST /lvar?name=X&unit=U&value=V&via=calc\|def\|app` | Writes `V` (invariant: `0.5`) to the L:var in unit `U`, then reads it back after 250 ms. `via=calc` (default) is the MobiFlight calculator, `V (>L:X, U)`, the path FBW L:vars need; `def` is a data-definition write in the unit; `app` is the app's own `SetLVar` routing (unit `number`). A write can read back on the next read, not the same one: read again to be sure. |
| `GET /hotkeys?filter=S` | Hotkey action names. |
| `POST /hotkey?action=A` | Runs a hotkey action exactly as if its key had been pressed (output and input mode are just the way to reach one). |
| `POST /eval` | Body is C#, run on the UI thread. Script state is kept between calls (`?reset=1` starts over). Globals: `Main` (MainForm), `Sim` (SimConnectManager), `Aircraft` (the current definition), `Announcer`, `Out`/`Print(x)`, and `Get(obj, "member")`, `Set(obj, "member", value)`, `Call(obj, "method", args…)`, `Type("Name")` to reach private and internal members by reflection. |
| `GET /screenshot?x=X&y=Y&w=W&h=H` | The sim window as a PNG, through the display reads' `ScreenshotService` (so a BA window on top is not in it). `x`/`y`/`w`/`h` crop it, in the full picture's pixels, window frame included. A minimized sim is restored first, without taking focus. `tools/devserver.sh shot file.png ['x=..&y=..&w=..&h=..']` saves it. |
| `GET /camera` | Camera state, view type and index, and the saved home if the server moved the camera. |
| `POST /camera?type=T&index=I` | Moves the camera: type 1 pilot views, 2 instrument views, 3 quickviews (the aircraft's cameras.cfg order). The first move saves the view it found as home. Written as the display reads' restore writes (index 0, type, index, a frame apart) and confirmed by a read-back that must still hold after a settle; the answer says `moved` or `did not hold`. |
| `GET /web?form=F&control=C&tree=1` | A BA window's web page (a WebView2: the EFB windows, the flyPad, document readers), through the browser's DevTools protocol. Without `tree`: the page title and the focused element as the screen reader is handed it (role, name, value, states; "nothing (the page itself)" when only the body has focus). `tree=1&max=N`: the page's accessibility tree in reading order, ignored nodes and text that only repeats its parent's name left out: what NVDA's browse mode reads. |
| `POST /web?form=F&key=K&n=N&shift=1&ctrl=1&alt=1` / `POST /web?form=F&type=TEXT` | Keys into the page as a keyboard user's: a keyDown carrying the character it types (so Enter and Space activate) and a keyUp, through the page's own handlers; `type` sends each character that way. Needs no mouse and no window focus. Answers the new focus and every line BA said meanwhile (`wait=` ms, default 300). Keys: Tab, Enter, Space, Escape, Backspace, Delete, the arrows, Home, End, PageUp, PageDown, F1–F12, or one character. Checked 2026-12-12 on the Fenix EFB: Tab/Shift+Tab through the header, Enter opened Takeoff, typing filled TOW. NVDA's browse-mode arrows never reach a page, so they have no key here: read `tree` instead. |
| `POST /mouse?do=A&x=X&y=Y` | Real mouse input in the sim, at the pixels of a `/screenshot` picture. `A`: `move`, `click`, `double`, `right`, `hold` (`ms=`), `wheel` (`n=` notches, minus scrolls down), `drag` or `rdrag` (right-button drag, which pans the cockpit camera) to `x2=`,`y2=`. The sim ignores posted mouse messages, so this takes the one real pointer and brings the sim to the front (restoring it if minimized); before every press or notch it checks the sim is in front and under the pointer, and stops if not. Afterwards the pointer goes back and the window that had focus gets it back (checked 2026-12-12: Chrome before and after). No usage rule is built in: judge when taking the pointer is fine. |
| `POST /camera?restore=1` | Puts the camera back on the saved home, the same way; home is kept until a restore lands. Always restore before handing the sim back. |

## What it can and cannot see

- `/speech` hears only the app's own announcements. What the screen reader says about a focused control never passes through the app: check that with `/form` (what the control holds) and `/msaa` (what the screen reader is handed).
- `/msaa` is MSAA. NVDA reads some controls through UI Automation instead, so a node can look right here and still read differently. Capturing NVDA's own speech needs an NVDA add-on; not built yet.
- `key` cannot hold modifiers (it posts messages; Windows reads Ctrl/Alt/Shift from the real keyboard). Fire global hotkeys with `/hotkey` instead. The reverse also happened: a WinForms window adds the modifiers the UI thread's key state still holds, so a Ctrl whose release went to another window turned a posted Enter into Ctrl+Enter (2026-12-11, C680 touchscreen, where it pushed the COM knob). Since 2026-12-12 `key` and `type` clear, in the UI thread's key state, every Ctrl, Shift, Alt or Windows key the real keyboard (`GetAsyncKeyState`) does not hold before sending, for every window; the answer says `cleared stale Ctrl…` when it did. A modifier really held on the keyboard is kept and named in the answer.
- Anything about an aircraft needs the simulator running with that aircraft loaded; the server only removes the "press this and tell me what it said" step.

## Gaps found in use

Things a check needed that no route gives yet, with the workaround used. Each is a candidate route.

- **A virtual-mode list view** (2026-11-05, Location Info). `/form?items=1` threw on a `ListView` with `VirtualMode` (its item collection cannot be enumerated). Done 2026-12-12: rows are read through the `Items[i]` indexer, capped at 2000.
- **Control names with spaces** (2026-11-05). `control=Show filters and search` in a `/ui` URL failed silently: curl refuses a raw space, and `-s` hid its error. Done 2026-12-12: `tools/devserver.sh` encodes spaces in a route and shows curl's errors (`-sS`), and `/ui` answers a control it cannot find with a 404 naming the control and the window.
- **A `/ui` change right after opening a panel** (2026-12-06, C680 panels). A change sent within about 150 ms of opening a panel said "selected" and sent nothing. The cause: opening a panel only starts the 150 ms panel-list debounce (`PanelsListBox_SelectedIndexChanged`), the timer's tick builds the controls in a `BeginInvoke` with `_buildingPanel` set (`PanelLoadTimer_Tick`), and a one-shot 200 ms timer clears the flag after the build; until then the window holds the old panel's controls, and every panel combo's `SelectionChangeCommitted` handler returns early on `_buildingPanel`. Done 2026-12-12: `/ui` waits until neither the debounce nor the build is pending (`IDevHost.UiNotReady`), checking and acting in one UI-thread call. Checked live 2026-12-12 on the Fenix: it waited 194 ms and the seat belt sign changed.
- **A variable's display text** (2026-11-04, FBW unit checks). `/var` gave the cached value, not what a panel row shows; a display override reading sibling variables through the definition's panel handle (`_displaySim`, set in `OnDisplayPanelShown`) read nothing until a panel had been shown. Done 2026-12-12: `/var` and `/vars` show `shows "…"` through MainForm's own row formatter (`FormatPanelDisplayValue`, split out of `UpdateDisplayText`, so the two cannot disagree), `/var` lists the display panels that carry the variable, and `/var?panel=P` runs `OnDisplayPanelShown(P)` first. Checked live 2026-12-12 on the Fenix.
- **A fresh value in one call** (2026-11-04). `/var?refresh=1` returned the old cached value at once; the answer landed about a second later. Done 2026-12-12: refresh waits for the answer through `SimConnectManager.ReadFreshAsync` (`wait=`, default 2 s) on the UI thread's async path, and says plainly when none came. A var on its own SIM_FRAME subscription answers from its cache at once (at most a frame old), a PERIOD.SECOND one with its next delivery (up to a second). Checked live 2026-12-12 on the Fenix.
- **Reading or writing an L:var in a unit** (2026-11-04). The app reads an on-request L:var raw (as "number"), so neither `/var` nor `eval` could show what the sim converts a value to, and nothing wrote a test value. The workaround was `tools/coherent-eval.ps1 -Title A380X_Clock -ExprFile <file>` with `SimVar.GetSimVarValue/SetSimVarValue`. Done 2026-12-12: `GET /lvar` reads in a unit over one reused definition (`DEF_UNIT_READ`, request ids 395–398, [SIM-6]), `POST /lvar` writes through the calculator, a data definition or the app's `SetLVar` and reads back. Checked live 2026-12-12 on the Fenix.
- **Seeing and touching the sim as a sighted pilot does** (2026-12-11, owner's request, from the C680 G5000 comparison: what the avionics show could only be worked out from the WT source, never seen). Three routes, built on what the app already has:
  - *Camera*: read and set the view (cockpit, instrument views, panning), through the camera code the AI display reads use (`InstrumentViewSwitcher`, `SimConnectManager.Camera.cs`, `CameraHome`), and always able to put the pilot's view back.
  - *Screenshot*: return a PNG of the sim window or one region of it, through `ScreenshotService` (today only taken on demand by a pilot's display read, never by a developer).
  - *Mouse*: click, double-click, right-click, hold, drag and scroll wheel at a point in the sim window (client coordinates, as in the screenshot), so a cockpit or display control can be operated as a sighted pilot clicks it.
  Status 2026-12-12: the screenshot and the camera's view type and index are built (`/screenshot`, `/camera`, home kept until a restore lands). The mouse is built too (`/mouse`): posted mouse messages changed nothing (MSFS 2020, Fenix, 2026-12-12), real input (`SendInput`) zoomed the cockpit view with six wheel notches. The owner wants no usage rule on it, only the safety checks. Camera panning is `rdrag` (checked: 200 px turned the view right, and back); a drag sends relative moves, since the sim reads raw input and ignores a pointer jump. Not checked yet: a click on a cockpit control.
- **A long flight's speech** (2026-12-23, a 2-hour test flight). The speech log kept 1,000 lines: `/speech?since=N` answered `# 1440 older line(s) evicted`, and 16 minutes of speech (a whole First Officer flow) were gone because nobody had polled in that time. Done 2026-12-23: the buffer holds 50,000 lines (a ring, so a full one costs nothing per line), and every line also goes to `dev_speech.log` in the logs folder through `Log.Channel` ([CORE-14], [CORE-15]; rotated at 5 MB with three older files kept, like every log), whether or not anyone polls. Not checked live yet: that the file fills during a flight.

## Typical session

```bash
tools/devserver.sh launch                    # Debug build, server on, quiet
tools/devserver.sh get /state
tools/devserver.sh post "/hotkey?action=ReadHeading"
tools/devserver.sh speech 2000               # what it said
tools/devserver.sh get "/form?form=active&items=1"
tools/devserver.sh get "/msaa?form=FbwEfbForm&max=400"
tools/devserver.sh eval 'Sim.GetCachedVariableValue("A32NX_AUTOTHRUST_STATUS")'
tools/devserver.sh stop
```
