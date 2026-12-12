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
EXE="$REPO/MSFSBlindAssist/bin/x64/Debug/net10.0-windows/MSFSBlindAssist.exe"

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
    MSFSBA_DEV_QUIET=$quiet "$EXE" >/dev/null 2>&1 &
    disown || true
    for _ in $(seq 1 40); do
      if curl -sf "$(base)/health" >/dev/null 2>&1; then curl -s "$(base)/health"; rm -f "$DEV_DIR/speech.cursor"; exit 0; fi
      sleep 0.5
    done
    echo "the server did not come up within 20 s (see %APPDATA%\\MSFSBlindAssist\\logs\\debug.log)" >&2; exit 1 ;;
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
