---
paths:
  - "MSFSBlindAssist/Dev/**"
  - "MSFSBlindAssist/MainForm.DevServer.cs"
  - "MSFSBlindAssist/Accessibility/DevSpeechTap.cs"
  - "MSFSBlindAssist/Accessibility/ScreenReaderAnnouncer.cs"
  - "tools/devserver.sh"
  - "tests/MSFSBlindAssist.Tests/DevServerTests.cs"
---
# Developer server rules

Loaded when Claude reads matching code. Background: docs/dev-server.md. Full text of each rule: docs/invariants/dev-server.md.

- [DEV-1] The developer server starts ONLY in a Debug build (`#if DEBUG` in `DevServer.TryStart`, on there unless `MSFSBA_DEV=0`); the Roslyn scripting package stays Debug-conditional. Never start it from a Release path or a pilot-facing setting. Full: docs/invariants/dev-server.md#dev-1
- [DEV-2] Every route but `/health` needs the per-start `X-Dev-Token`, and `DevAccess.Check` refuses any request with an `Origin` header or a non-loopback `Host`: a browser page can POST to 127.0.0.1 without a preflight, and `/eval` runs any code. Full: docs/invariants/dev-server.md#dev-2
- [DEV-3] Every route that touches a control or app state runs on the UI thread through `OnUi`/`OnUiAsync`, with a timeout; never read a form, the aircraft or SimConnectManager from the server's own pool thread. Full: docs/invariants/dev-server.md#dev-3
- [DEV-4] `ScreenReaderAnnouncer` reports each line to `DevSpeechTap` BEFORE its `Suppressed` and `Muted` returns, so `/speech` shows dropped lines too; the tap stays one null check with no observer, and only the server and its Developer menu (`SetDevSpeech`, shown only while it runs) set `Muted`. Full: docs/invariants/dev-server.md#dev-4
- [DEV-5] `tools/devserver.sh launch` starts the app through WMI (`Win32_Process.Create`) with the shell's environment passed in, never as a shell child (`&`, `disown`) or with `Start-Process`: both stay in the caller's Windows job, and an interrupted Claude Code turn then kills the running app. Full: docs/invariants/dev-server.md#dev-5
