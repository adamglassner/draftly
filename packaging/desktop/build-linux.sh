#!/usr/bin/env bash
# Builds DraftHawk for Linux as an AppImage and a .tar.gz.
#   packaging/desktop/build-linux.sh <version> <linux-x64|linux-arm64>
set -euo pipefail
V="$1"; RID="$2"; ARCH="${RID#linux-}"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="$ROOT/dist-desktop"; PUB="$OUT/publish-$RID"
rm -rf "$PUB"; mkdir -p "$OUT"

dotnet publish "$ROOT/src/DraftHawk.Desktop/DraftHawk.Desktop.csproj" -c Release -r "$RID" --self-contained true \
  -p:Version="$V" -p:AssemblyVersion="$V.0" -p:FileVersion="$V.0" -p:InformationalVersion="$V" -o "$PUB"
chmod +x "$PUB/DraftHawk"

# .tar.gz: one folder, plus the menu entry, icon and a small installer for the menu entry
STAGE="$OUT/tar-$RID/DraftHawk"; rm -rf "$OUT/tar-$RID"; mkdir -p "$STAGE"
cp -R "$PUB/." "$STAGE/"
cp "$ROOT/packaging/desktop/drafthawk.desktop" "$STAGE/"
cp "$ROOT/assets/draftly-256.png" "$STAGE/drafthawk.png"
cat > "$STAGE/install-menu-entry.sh" <<'SH'
#!/bin/sh
# Adds DraftHawk to your applications menu (for this user only).
HERE="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$HOME/.local/share/applications" "$HOME/.local/share/icons/hicolor/256x256/apps"
cp "$HERE/drafthawk.png" "$HOME/.local/share/icons/hicolor/256x256/apps/drafthawk.png"
sed "s|^Exec=DraftHawk|Exec=\"$HERE/DraftHawk\"|" "$HERE/drafthawk.desktop" > "$HOME/.local/share/applications/drafthawk.desktop"
update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
echo "DraftHawk is now in your applications menu."
SH
chmod +x "$STAGE/install-menu-entry.sh"
tar -C "$OUT/tar-$RID" -czf "$OUT/DraftHawk-$V-linux-$ARCH.tar.gz" DraftHawk

# AppImage
APPDIR="$OUT/AppDir-$RID"; rm -rf "$APPDIR"; mkdir -p "$APPDIR/usr/bin"
cp -R "$PUB/." "$APPDIR/usr/bin/"
cp "$ROOT/packaging/desktop/drafthawk.desktop" "$APPDIR/"
cp "$ROOT/assets/draftly-256.png" "$APPDIR/drafthawk.png"
cat > "$APPDIR/AppRun" <<'RUN'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/DraftHawk" "$@"
RUN
chmod +x "$APPDIR/AppRun"
TOOL="$OUT/appimagetool"
TOOLARCH=$( [ "$ARCH" = arm64 ] && echo aarch64 || echo x86_64 )
if [ ! -x "$TOOL" ]; then
  curl -fsSL -o "$TOOL" "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-$TOOLARCH.AppImage"
  chmod +x "$TOOL"
fi
ARCH=$TOOLARCH "$TOOL" --appimage-extract-and-run "$APPDIR" "$OUT/DraftHawk-$V-linux-$ARCH.AppImage"
ls -la "$OUT"
