#!/bin/sh
# Arma los paquetes de IAConector para instalar con el instalador (lo mismo que publish.ps1 en Windows).
#
#   sh scripts/publish.sh                          todos: win-x64 osx-arm64 osx-x64 linux-x64 linux-arm64
#   sh scripts/publish.sh linux-x64 osx-arm64      solo esos runtimes
#   sh scripts/publish.sh --dist /tmp/dist          en otra carpeta (por defecto <repo>/dist)
#   sh scripts/publish.sh --version 1.4.0           estampa esa versión (sin ella queda 1.0.0-<fecha>)
#   sh scripts/publish.sh --install                 arma el de este equipo y lo instala con su install.sh (sin setup)
#   sh scripts/publish.sh --install --autostart     además deja el arranque automático (la primera vez)
#
# Por cada runtime publica un ejecutable autocontenido de un solo archivo (no hace falta .NET en el equipo de destino)
# y lo deja como iaconector-<runtime>.tar.gz (macOS y Linux) o .zip (Windows), junto con appsettings.json (la plantilla,
# sin credenciales), el instalador, el desinstalador, un README, config.example.json y VERSION. Nunca copia los
# appsettings de la carpeta del proyecto, que pueden tener credenciales. Al terminar escribe SHA256SUMS con el hash de
# cada paquete de la carpeta.

set -eu

REPO="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="$REPO/IAConector.Worker/IAConector.Worker.csproj"
INSTALL_SOURCE="$REPO/scripts/install"
DIST="$REPO/dist"
CONFIGURATION="Release"
RUNTIMES=""
VERSION=""
INSTALL=0
AUTOSTART=""

while [ $# -gt 0 ]; do
    case "$1" in
        --dist) shift; DIST="${1:?Falta la carpeta después de --dist}" ;;
        --configuration) shift; CONFIGURATION="${1:?Falta la configuración después de --configuration}" ;;
        --version) shift; VERSION="${1:?Falta la versión después de --version}" ;;
        --install) INSTALL=1 ;;
        --autostart) AUTOSTART="--autostart" ;;
        -h|--help) sed -n '2,16p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        -*) echo "No conozco la opción $1." >&2; exit 2 ;;
        *) RUNTIMES="$RUNTIMES $1" ;;
    esac
    shift
done
current_rid() {
    case "$(uname -s)-$(uname -m)" in
        Darwin-arm64) echo osx-arm64 ;;
        Darwin-*) echo osx-x64 ;;
        Linux-aarch64|Linux-arm64) echo linux-arm64 ;;
        Linux-*) echo linux-x64 ;;
        *) echo "" ;;
    esac
}

if [ "$INSTALL" -eq 1 ] && [ -z "$RUNTIMES" ]; then
    RUNTIMES="$(current_rid)"
    [ -n "$RUNTIMES" ] || { echo "--install es para macOS y Linux; en Windows usa publish.ps1 -Install." >&2; exit 1; }
fi
if [ -n "$AUTOSTART" ] && [ "$INSTALL" -eq 0 ]; then
    echo "--autostart va con --install." >&2
    exit 2
fi
[ -n "$RUNTIMES" ] || RUNTIMES="win-x64 osx-arm64 osx-x64 linux-x64 linux-arm64"
if [ -n "$VERSION" ] && ! printf '%s' "$VERSION" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$'; then
    echo "La versión '$VERSION' no tiene la forma X.Y.Z (o X.Y.Z-sufijo)." >&2
    exit 2
fi

command -v dotnet >/dev/null 2>&1 || { echo "No encontré dotnet en el PATH. Instala el SDK de .NET 10." >&2; exit 1; }
[ -f "$PROJECT" ] || { echo "No encontré $PROJECT." >&2; exit 1; }

mkdir -p "$DIST"
DIST="$(cd "$DIST" && pwd)"
COMMIT="$(git -C "$REPO" rev-parse --short HEAD 2>/dev/null || echo 'sin commit')"
DESCRIPTION="${VERSION:+$VERSION, }commit $COMMIT, publicado el $(date '+%Y-%m-%d %H:%M:%S')"

zip_folder() {
    # zip_folder <carpeta base> <nombre> <archivo.zip>
    if command -v zip >/dev/null 2>&1; then
        (cd "$1" && zip -qr "$3" "$2")
    elif command -v python3 >/dev/null 2>&1; then
        (cd "$1" && python3 -m zipfile -c "$3" "$2")
    else
        echo "Para el paquete de Windows hace falta zip o python3." >&2
        return 1
    fi
}

package() {
    rid="$1"
    name="iaconector-$rid"
    staging="$DIST/$name.building"
    package_dir="$staging/$name"
    case "$rid" in
        win-*) exe="iaconector.exe"; archive="$DIST/$name.zip"; scripts="install.ps1 uninstall.ps1" ;;
        *) exe="iaconector"; archive="$DIST/$name.tar.gz"; scripts="install.sh uninstall.sh" ;;
    esac

    rm -rf "$staging"
    echo "Publico $rid..."
    dotnet publish "$PROJECT" --configuration "$CONFIGURATION" --runtime "$rid" --self-contained true \
        --output "$staging/publish" --nologo \
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
        -p:DebugType=None -p:DebugSymbols=false ${VERSION:+"-p:Version=$VERSION"}
    [ -f "$staging/publish/$exe" ] || { echo "La publicación de $rid no dejó $exe." >&2; exit 1; }

    [ -d "$staging/publish/runtimes" ] || { echo "La publicación de $rid no dejó la carpeta runtimes (whisper.cpp)." >&2; exit 1; }

    mkdir -p "$package_dir"
    cp "$staging/publish/$exe" "$package_dir/"
    chmod 755 "$package_dir/$exe"
    cp -R "$staging/publish/runtimes" "$package_dir/"
    cp "$REPO/IAConector.Worker/appsettings.template.json" "$package_dir/appsettings.json"
    cp "$INSTALL_SOURCE/README.md" "$INSTALL_SOURCE/config.example.json" "$package_dir/"
    for script in $scripts; do
        case "$script" in
            *.sh) tr -d '\r' < "$INSTALL_SOURCE/$script" > "$package_dir/$script"; chmod 755 "$package_dir/$script" ;;
            *) cp "$INSTALL_SOURCE/$script" "$package_dir/" ;;
        esac
    done
    printf '%s, %s\n' "$DESCRIPTION" "$rid" > "$package_dir/VERSION"

    rm -f "$archive"
    case "$archive" in
        *.zip) zip_folder "$staging" "$name" "$archive" ;;
        *) tar -czf "$archive" -C "$staging" "$name" ;;
    esac
    if [ "$INSTALL" -eq 1 ] && [ "$rid" = "$(current_rid)" ]; then
        echo "Instalo $name en este equipo..."
        sh "$package_dir/install.sh" --no-setup $AUTOSTART
    fi
    rm -rf "$staging"
}

write_checksums() {
    (
        cd "$DIST"
        set -- iaconector-*.zip iaconector-*.tar.gz
        files=""
        for file in "$@"; do
            [ -f "$file" ] && files="$files $file"
        done
        [ -n "$files" ] || return 0
        if command -v sha256sum >/dev/null 2>&1; then
            sha256sum $files > SHA256SUMS
        else
            shasum -a 256 $files > SHA256SUMS
        fi
    )
}

for rid in $RUNTIMES; do
    package "$rid"
done
write_checksums

echo
echo "Paquetes en $DIST ($DESCRIPTION):"
for rid in $RUNTIMES; do
    for archive in "$DIST/iaconector-$rid.zip" "$DIST/iaconector-$rid.tar.gz"; do
        if [ -f "$archive" ]; then
            size="$(du -k "$archive" | cut -f1)"
            printf '  %-32s %6s KB\n' "$(basename "$archive")" "$size"
        fi
    done
done
