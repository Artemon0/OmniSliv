#!/usr/bin/env bash
set -euo pipefail
tmp=$(mktemp -d)
tar -xzf artifacts/releases/*-linux-x64.tar.gz -C "$tmp"
cd "$tmp/OmniSliv-linux-x64"
export OMNI_TOKEN=$(openssl rand -hex 24)
./resources/backend/OmniDesk.Backend >../backend.log 2>&1 &
pid=$!
trap 'kill "$pid" 2>/dev/null || true' EXIT
for i in {1..60}; do
  port=$(awk '/OMNI_READY/ {print $2; exit}' ../backend.log)
  if [[ -n "$port" ]]; then
    curl -fsS --max-time 10 -H "X-Omni-Token: $OMNI_TOKEN" "http://127.0.0.1:$port/api/settings" -o /dev/null
    exit 0
  fi
  kill -0 "$pid" || break
  sleep 1
done
cat ../backend.log
exit 1
