# Developer server — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/dev-server.md`, which Claude Code loads when it reads matching code. Background: [dev-server.md](../dev-server.md).

## DEV-1

- The developer server is a developer tool, not a feature. `DevServer.TryStart` returns at once unless the build defines `DEBUG`; in a Debug build it starts with the app unless `MSFSBA_DEV=0` is set (on by default since 2026-10-08, the owner's choice: the person building Debug from source is the developer it serves, and the token keeps other processes out). If it is ever offered to other contributors, revisit whether their Debug builds should start it unasked. The rest of `Dev/` compiles in Release so it cannot rot and stays testable, but nothing there runs without `TryStart`. The `Microsoft.CodeAnalysis.CSharp.Scripting` package is referenced only under `Configuration == Debug`, and `DevEval` compiles its scripting code only under `#if DEBUG`, so a Release build ships no compiler. Never add a settings toggle, menu item or hotkey that starts the server: a pilot must not be able to open a code-execution endpoint by accident. → [dev-server.md](../dev-server.md)

## DEV-2

- `/eval` runs arbitrary C# inside the app, so binding loopback is not enough on its own. A web page in any browser on the same machine can send a "simple" cross-origin POST to `http://127.0.0.1:8790/eval` with no preflight; the browser always attaches `Origin`, and it cannot add `X-Dev-Token` without a CORS preflight this server never answers. A DNS-rebinding page reaches loopback under its own host name. So `DevAccess.Check` refuses any request with an `Origin` header and any `Host` that is not `127.0.0.1`, `localhost` or `::1`, and every route except `/health` requires the token, which is random per start, written to the user's own `%APPDATA%` and deleted on stop. Do not exempt another route from the token, and do not answer CORS preflights. → [dev-server.md](../dev-server.md)

## DEV-3

- The HTTP server serves each connection on a pool thread. WinForms controls, the aircraft definitions and most of `SimConnectManager` belong to the UI thread (`SimConnectManager.RequestVariable` posts itself there, [SIM-5]). Every route that reads or drives app state goes through `DevServer.OnUi`/`OnUiAsync`, which `BeginInvoke`s the work and waits with a timeout, so a busy or hung UI thread returns a 504 rather than hanging the request, and a modal dialog (which pumps messages) still lets the work run. `/eval` runs as an async lambda on the UI thread so a script's `await` resumes there. Only `/health`, `/help`, `/speech`, `/quiet` and `/hotkeys` stay off the UI thread: they touch thread-safe state only. → [dev-server.md](../dev-server.md)

## DEV-4

- The developer driver cannot hear the screen reader, so `/speech` is its ears, and a line the announcer dropped is as important to see as one it spoke (a callout lost to the detect grace period is exactly the bug to find). `Announce` and `AnnounceWithQueue` report a `Suppressed` line as `SpeechKind.Suppressed` before returning, and all three entry points report before the `DevSpeechTap.Muted` return. `DevSpeechTap.Report` is a single null check when no observer is attached, so a normal run pays nothing, and it swallows observer exceptions so a diagnostic hook can never break speech. Only `DevServer` sets `Muted` (via `/quiet` or `MSFSBA_DEV_QUIET`), and the Developer menu's Speech item (`MainForm.SetDevSpeech`, added only while the server runs, so a pilot's build never has it); `DevServer.Stop` clears it. → [dev-server.md](../dev-server.md)
