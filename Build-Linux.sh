#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
version=$(node -p "require('./desktop-source/package.json').version")
# Compile shared WinRT references, but bundle the Linux apphost and runtime.
dotnet publish backend-source -c Release -r linux-x64 --self-contained true \
  -p:EnableWindowsTargeting=true -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=false -p:DebugType=None -o artifacts/backend-linux-x64
npm --prefix desktop-source ci --no-audit --no-fund
npm --prefix desktop-source run package:linux
bundle=OmniSliv-linux-x64
dir="artifacts/desktop/$version"
test -x "$dir/$bundle/OmniSliv"
chmod +x "$dir/$bundle/resources/backend/OmniDesk.Backend"
chmod -R a+rX "$dir/$bundle"
if find "$dir/$bundle" \( -iname '*.dll' -o -iname '*.exe' \) -print -quit | grep -q .; then
  echo "Windows binaries found in Linux package" >&2
  exit 1
fi
test -f "$dir/$bundle/resources/app.asar.unpacked/node_modules/koffi/build/koffi/linux_x64/koffi.node"
while IFS= read -r -d '' file; do
  file -b "$file" | grep -q 'ELF 64-bit.*x86-64' || { echo "Invalid Linux binary: $file" >&2; exit 1; }
done < <(find "$dir/$bundle" -type f \( -name '*.so' -o -name '*.so.*' -o -name '*.node' -o -name OmniSliv -o -name OmniDesk.Backend \) -print0)
mkdir -p artifacts/releases
archive="OmniSliv-$version-linux-x64.tar.gz"
tar -czf "artifacts/releases/$archive" -C "$dir" "$bundle"
(cd artifacts/releases && sha256sum "$archive" > "$archive.sha256")
