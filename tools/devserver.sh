#!/usr/bin/env bash
# Talks to MSFS Blind Assist's developer server (docs/dev-server.md). Git Bash or any POSIX shell.
#
#   tools/devserver.sh launch [--loud]    start the Debug build with the server on (quiet unless --loud)
#   tools/devserver.sh get /state         any GET route (query string included)
#   tools/devserver.sh post /hotkey?action=ShowChecklist [body]
#   tools/devserver.sh eval 'Aircraft.AircraftCode'     C# body; '-' reads it from stdin
#   tools/devserver.sh speech [wait_ms]   new spoken lines since the last call (cursor kept in the dev folder)
#   tools/devserver.sh shot file.png ['x=0&y=0&w=400&h=300']   the sim window as a PNG, optionally cropped
#   tools/devserver.sh stop               close the app through the server
set -euo pipefail

DEV_DIR="${APPDATA:-$HOME/AppData/Roaming}/MSFSBlindAssist/dev"
REPO="$(cd "$(dirname "$0")/.." && pwd)"
# MSFSBA_DEV_EXE starts another exe instead (a stand-in, to test launch itself).
EXE="${MSFSBA_DEV_EXE:-$REPO/MSFSBlindAssist/bin/x64/Debug/net10.0-windows/MSFSBlindAssist.exe}"

port() { cat "$DEV_DIR/devserver.port" 2>/dev/null || echo 8790; }
token() {
  [[ -f "$DEV_DIR/devserver.token" ]] || { echo "no token: is the app running with the server on? (tools/devserver.sh launch)" >&2; exit 1; }
  cat "$DEV_DIR/devserver.token"
}
base() { echo "http://127.0.0.1:$(port)"; }
# A route as typed may hold spaces (control=Show filters and search); curl refuses a raw space
# in a URL, and under -s said nothing, so encode them. Everything else is sent as given.
route() { local r="${1:?route}"; printf '%s' "${r// /%20}"; }

cmd="${1:-}"; shift || true
case "$cmd" in
  launch)
    [[ -f "$EXE" ]] || { echo "build first: dotnet build MSFSBlindAssist.sln -c Debug" >&2; exit 1; }
    quiet=1; [[ "${1:-}" == "--loud" ]] && quiet=0
    # Started through WMI (Win32_Process.Create), so the app is a child of the WMI host and not
    # of this shell: a shell child, even a disowned one, stays in the caller's Windows job and
    # process tree, and an interrupted Claude Code turn killed the running app with them
    # (2026-12-23, four times). PowerShell's Start-Process stays in the job too (measured).
    # WMI gives a new process only the system's environment, so this shell's is passed whole.
    win_exe="$(cygpath -w "$EXE" 2>/dev/null || printf '%s' "$EXE")"
    pid="$(MSFSBA_DEV_QUIET=$quiet MSFSBA_LAUNCH_EXE="$win_exe" powershell.exe -NoProfile -NonInteractive -Command '
      $exe = $env:MSFSBA_LAUNCH_EXE; Remove-Item env:MSFSBA_LAUNCH_EXE
      $vars = [string[]](Get-ChildItem env: | ForEach-Object { $_.Name + "=" + $_.Value })
      $startup = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{ EnvironmentVariables = $vars }
      $made = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
        CommandLine = [char]34 + $exe + [char]34; CurrentDirectory = (Split-Path $exe); ProcessStartupInformation = $startup }
      if ($made.ReturnValue -ne 0) { [Console]::Error.WriteLine("Win32_Process.Create returned " + $made.ReturnValue); exit 1 }
      $made.ProcessId' | tr -d '\r\n')" || true
    [[ "$pid" =~ ^[0-9]+$ ]] || { echo "could not start the app detached (WMI); start $EXE yourself" >&2; exit 1; }
    # Only the app just started counts: an instance already running answers /health too.
    health=""
    for _ in $(seq 1 40); do
      health="$(curl -sf "$(base)/health" 2>/dev/null || true)"
      if [[ "$health" == *"pid=$pid "* ]]; then echo "$health"; rm -f "$DEV_DIR/speech.cursor"; exit 0; fi
      sleep 0.5
    done
    if [[ -n "$health" ]]; then
      echo "started pid $pid, but the server answering is another instance ($health): close that one first" >&2
    else
      echo "started pid $pid, but its server did not come up within 20 s (see %APPDATA%\\MSFSBlindAssist\\logs\\debug.log)" >&2
    fi
    exit 1 ;;
  get)
    r="$(route "${1:-}")"
    curl -sS -H "X-Dev-Token: $(token)" "$(base)$r" ;;
  post)
    r="$(route "${1:-}")"; shift || true
    curl -sS -X POST -H "X-Dev-Token: $(token)" --data-binary "${1:-}" "$(base)$r" ;;
  eval)
    body="${1:?C# source, or - for stdin}"; [[ "$body" == "-" ]] && body="$(cat)"
    curl -s -X POST -H "X-Dev-Token: $(token)" --data-binary "$body" "$(base)/eval"; echo ;;
  speech)
    since=$(cat "$DEV_DIR/speech.cursor" 2>/dev/null || echo 0)
    out=$(curl -s -H "X-Dev-Token: $(token)" "$(base)/speech?since=$since&wait=${1:-0}")
    next=$(printf '%s\n' "$out" | sed -n 's/^next //p' | tail -1)
    [[ -n "$next" ]] && echo "$next" > "$DEV_DIR/speech.cursor"
    printf '%s\n' "$out" | sed '/^next /d' ;;
  shot)
    out="${1:?output .png file}"
    code=$(curl -s -o "$out" -w '%{http_code}' -H "X-Dev-Token: $(token)" "$(base)/screenshot${2:+?${2// /%20}}")
    [[ "$code" == "200" ]] && echo "$out" || { cat "$out" >&2; rm -f "$out"; exit 1; } ;;
  stop)
    curl -s -X POST -H "X-Dev-Token: $(token)" --data-binary 'Main.BeginInvoke(new Action(() => Main.Close())); "closing"' "$(base)/eval"; echo ;;
  *)
    sed -n '2,10p' "$0"; exit 1 ;;
esac
