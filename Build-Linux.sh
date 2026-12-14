#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
version=$(node -p "require('./desktop-source/package.json').version")
# Compile shared WinRT references, but bundle the Linux apphost and runtime.
dotnet publish backend-source -c Release -r linux-x64 --self-contained true \
  -p:EnableWindowsTargeting=true -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o artifacts/backend-linux-x64
npm --prefix desktop-source ci --no-audit --no-fund
npm --prefix desktop-source run package:linux
bundle=OmniSliv-linux-x64
dir="artifacts/desktop/$version"
test -x "$dir/$bundle/OmniSliv"
chmod +x "$dir/$bundle/resources/backend/OmniDesk.Backend"
mkdir -p artifacts/releases
archive="OmniSliv-$version-linux-x64.tar.gz"
tar -czf "artifacts/releases/$archive" -C "$dir" "$bundle"
(cd artifacts/releases && sha256sum "$archive" > "$archive.sha256")
