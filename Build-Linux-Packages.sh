#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
out="$PWD/artifacts/releases"
version=$(node -p "require('./desktop-source/package.json').version")
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
revision=1
tag=${TAG:-${GITHUB_REF_NAME:-}}
if [[ "$tag" == "v$version"-fix* && "$tag" =~ -fix([0-9]+)$ ]]; then
  revision=$((10#${BASH_REMATCH[1]} + 1))
fi
base="OmniSliv-$version-linux-x64"
(cd "$out" && sha256sum -c "$base.tar.gz.sha256")
work=$(mktemp -d)
root="$work/root"
mkdir -p "$root/opt" "$root/usr/share/applications" "$root/usr/share/icons/hicolor/512x512/apps" "$root/usr/bin"
tar -xzf "$out/$base.tar.gz" -C "$root/opt"
mv "$root/opt/OmniSliv-linux-x64" "$root/opt/omnisliv"
chmod -R a+rX "$root/opt/omnisliv"
ln -s ../../opt/omnisliv/OmniSliv "$root/usr/bin/omnisliv"
icon="$root/usr/share/icons/hicolor/512x512/apps/omnisliv.png"
install -m644 desktop-source/assets/icon.png "$icon"
desktop="$root/usr/share/applications/omnisliv.desktop"
cat > "$desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=OmniSliv
Exec=omnisliv
Icon=omnisliv
Terminal=false
Categories=Utility;
EOF
desktop-file-validate "$desktop"
mkdir -p "$work/rpm"/{BUILD,RPMS,SOURCES,SPECS,SRPMS}
cat > "$work/omnisliv.spec" <<EOF
%global __os_install_post %{nil}
%global debug_package %{nil}
%global _binary_payload w3.gzdio
Name: omnisliv
Version: $version
Release: $revision
Summary: OmniSliv desktop utilities
License: LicenseRef-Proprietary
AutoReqProv: no
Requires: glib2, xdg-utils, coreutils, gtk3, nss, alsa-lib, libXScrnSaver, libX11, libXtst, libdrm, mesa-libgbm, libxkbcommon, libnotify, libstdc++
Recommends: tesseract, tesseract-langpack-eng, xorriso, systemd, espeak-ng
%description
OmniSliv desktop utilities for Linux x86_64.
%install
mkdir -p "%{buildroot}"
cp -a "$root/." "%{buildroot}/"
%files
/opt/omnisliv
/usr/bin/omnisliv
/usr/share/applications/omnisliv.desktop
/usr/share/icons/hicolor/512x512/apps/omnisliv.png
EOF
rpmbuild -bb --define "_topdir $work/rpm" "$work/omnisliv.spec"
cp "$work"/rpm/RPMS/x86_64/*.rpm "$out/$base.rpm"
mkdir "$root/DEBIAN"
cat > "$root/DEBIAN/control" <<EOF
Package: omnisliv
Version: $version-$revision
Architecture: amd64
Maintainer: OmniSliv <119106910+Artemon0@users.noreply.github.com>
Section: utils
Priority: optional
Installed-Size: $(du -sk "$root" | cut -f1)
Recommends: tesseract-ocr, tesseract-ocr-eng, xorriso, ffmpeg, systemd, espeak-ng
Depends: libglib2.0-bin, xdg-utils, coreutils, libgtk-3-0 | libgtk-3-0t64, libnss3, libasound2 | libasound2t64, libxss1, libx11-6, libxtst6, libdrm2, libgbm1, libxkbcommon0, libnotify4, libstdc++6
Description: OmniSliv desktop utilities for Linux x86_64
EOF
dpkg-deb --root-owner-group -Zgzip -z3 --build "$root" "$out/$base.deb"

# Use the same immutable payload for the portable AppImage.
app="$work/OmniSliv.AppDir"
mkdir "$app"
cp -a "$root/opt/omnisliv" "$app/omnisliv-app"
cp "$icon" "$desktop" "$app/"
cat > "$app/AppRun" <<'EOF'
#!/bin/sh
exec "$(dirname "$(readlink -f "$0")")/omnisliv-app/OmniSliv" "$@"
EOF
chmod +x "$app/AppRun"
cd "$work"
curl -fsSL --retry 3 https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage -o tool
curl -fsSL --retry 3 https://github.com/AppImage/type2-runtime/releases/download/continuous/runtime-x86_64 -o runtime
sha256sum -c <<'EOF'
e8c1169c4af66c3184d7ee110713d4be04befe671fa358e2c1591ee840553b03  tool
617aa77314d57c8b8e4fae9c3f0b35af7b30d5529cb69e98f64f92510ed98a46  runtime
EOF
chmod +x tool
ARCH=x86_64 ./tool --appimage-extract-and-run --runtime-file "$work/runtime" --comp zstd "$app" "$out/$base.AppImage"
chmod +x "$out/$base.AppImage"

# Verify every application file after extraction, including execution permissions.
dpkg-deb -x "$out/$base.deb" deb
mkdir rpm-check
(cd rpm-check && rpm2cpio "$out/$base.rpm" | cpio -idm --quiet)
"$out/$base.AppImage" --appimage-extract >/dev/null
for dir in deb/opt/omnisliv rpm-check/opt/omnisliv squashfs-root/omnisliv-app; do
  diff -qr "$root/opt/omnisliv" "$dir"
  test -x "$dir/OmniSliv"
  test -x "$dir/resources/backend/OmniDesk.Backend"
done
test -x squashfs-root/AppRun
for launch in deb/usr/bin/omnisliv rpm-check/usr/bin/omnisliv squashfs-root/AppRun; do
  profile=$(mktemp -d)
  log="$profile/launch.log"
  status=0
  # Keep each Electron instance and its X server in a separate timeout group.
  HOME="$profile" XDG_CONFIG_HOME="$profile/config" OMNI_DATA="$profile/data" \
    timeout -k 5 16 xvfb-run -a "./$launch" --user-data-dir="$profile/user" \
      --no-sandbox --disable-gpu >"$log" 2>&1 || status=$?
  if [[ "$status" != 124 ]] || ! grep -q 'окно показано' "$log"; then
    cat "$log"
    exit 1
  fi
  echo "Verified $launch"
done
cd "$out"
for pkg in "$base".{deb,rpm,AppImage}; do
  sha256sum "$pkg" > "$pkg.sha256"
done
