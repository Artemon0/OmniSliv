#!/usr/bin/env bash
set -euo pipefail
tmp=$(mktemp -d)
tests="$PWD/.github"
mkdir -p "$tmp/home" "$tmp/bin"
export HOME="$tmp/home" PATH="$tmp/bin:$PATH" XDG_DATA_HOME="$tmp/home/.local/share"
printf '#!/bin/sh\nprintf "%%s" "$1" > "$HOME/editor-path"\n' > "$tmp/bin/code"
chmod +x "$tmp/bin/code"
printf '#!/bin/sh\necho " 0: +*DP-1 1920/500x1080/300-1920+0 DP-1"\n' > "$tmp/bin/xrandr"
chmod +x "$tmp/bin/xrandr"
tar -xzf artifacts/releases/*-linux-x64.tar.gz -C "$tmp"
cd "$tmp/OmniSliv-linux-x64"
export OMNI_DATA="$tmp/profile"
export OMNI_TOKEN
OMNI_TOKEN=$(openssl rand -hex 24)
./resources/backend/OmniDesk.Backend >../backend.log 2>&1 &
pid=$!
trap 'kill "$pid" 2>/dev/null || true' EXIT
for i in {1..60}; do
  port=$(awk '/OMNI_READY/ {print $2; exit}' ../backend.log)
  if [[ -n "$port" ]]; then
    curl -fsS --max-time 10 -H "X-Omni-Token: $OMNI_TOKEN" "http://127.0.0.1:$port/api/settings" -o /dev/null
    /usr/bin/python3 "$tests/test-linux.py" "$port" || { tail -60 ../backend.log; exit 1; }
    kill "$pid"
    wait "$pid" || true
    trap - EXIT
    unset OMNI_TOKEN
    # Xvfb runs only in the disposable CI VM, without a desktop session.
    xvfb-run -a timeout 60 ./OmniSliv --no-sandbox --disable-gpu >../desktop.log 2>&1 &
    pid=$!
    trap 'kill "$pid" 2>/dev/null || true' EXIT
    for i in {1..60}; do
      if grep -q 'окно показано' ../desktop.log; then
        sleep 3
        kill -0 "$pid"
        exit 0
      fi
      kill -0 "$pid" || break
      sleep 1
    done
    cat ../desktop.log
    exit 1
  fi
  kill -0 "$pid" || break
  sleep 1
done
cat ../backend.log
exit 1
