#!/usr/bin/env bash
# Construit dist/Muralis-<version>-x86_64.AppImage à partir de src/Muralis.Desktop.
# Usage : packaging/linux/build-appimage.sh   (depuis n'importe où ; .NET 10 SDK requis)
# appimagetool est téléchargé à une version figée et vérifié par empreinte, dans
# packaging/linux/.cache (non versionné) ; APPIMAGETOOL=<chemin> pour en fournir un.
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
project="$root/src/Muralis.Desktop/Muralis.Desktop.csproj"
id=io.github.aetherishq.Muralis

tool_version=1.9.1
tool_sha256=ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0

version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$project" | head -n 1)
[ -n "$version" ] || { echo "Version introuvable dans $project" >&2; exit 1; }

work="$root/artifacts/appimage"
appdir="$work/Muralis.AppDir"
rm -rf "$work"
mkdir -p "$appdir/usr/bin" "$appdir/usr/share/applications" "$appdir/usr/share/metainfo" \
  "$appdir/usr/share/icons/hicolor/scalable/apps" "$appdir/usr/share/icons/hicolor/256x256/apps"

# Autonome (aucun runtime .NET requis sur la machine), mais pas en fichier unique : dans une
# AppImage, les bibliothèques natives (Skia, HarfBuzz) restent à côté de l'exécutable.
dotnet publish "$project" -c Release -r linux-x64 --self-contained \
  -p:PublishSingleFile=false -p:DebugType=none -o "$appdir/usr/bin"

cat > "$appdir/AppRun" <<'RUN'
#!/bin/sh
here=$(dirname "$(readlink -f "$0")")
exec "$here/usr/bin/muralis" "$@"
RUN
chmod +x "$appdir/AppRun"

install -m 644 "$here/$id.desktop" "$appdir/usr/share/applications/$id.desktop"
install -m 644 "$here/$id.metainfo.xml" "$appdir/usr/share/metainfo/$id.metainfo.xml"
install -m 644 "$root/assets/muralis.svg" "$appdir/usr/share/icons/hicolor/scalable/apps/muralis.svg"
install -m 644 "$here/muralis.png" "$appdir/usr/share/icons/hicolor/256x256/apps/muralis.png"
# appimagetool attend le .desktop et l'icône à la racine de l'AppDir.
ln -s "usr/share/applications/$id.desktop" "$appdir/$id.desktop"
ln -s usr/share/icons/hicolor/256x256/apps/muralis.png "$appdir/muralis.png"
ln -s muralis.png "$appdir/.DirIcon"

tool=${APPIMAGETOOL:-}
if [ -z "$tool" ]; then
  tool="$here/.cache/appimagetool-$tool_version-x86_64.AppImage"
  if [ ! -x "$tool" ]; then
    mkdir -p "$here/.cache"
    curl -fsSL -o "$tool.part" \
      "https://github.com/AppImage/appimagetool/releases/download/$tool_version/appimagetool-x86_64.AppImage"
    echo "$tool_sha256  $tool.part" | sha256sum -c --quiet -
    chmod +x "$tool.part"
    mv "$tool.part" "$tool"
  fi
fi

mkdir -p "$root/dist"
out="$root/dist/Muralis-$version-x86_64.AppImage"
# --appimage-extract-and-run : appimagetool tourne aussi sans FUSE (conteneurs de CI).
ARCH=x86_64 "$tool" --appimage-extract-and-run --no-appstream "$appdir" "$out"
echo "AppImage : $out"
