#!/usr/bin/env bash
set -euo pipefail
tmp=$(mktemp -d)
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
