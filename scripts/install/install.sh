#!/bin/sh
# Instala IAConector para tu usuario en macOS o Linux, sin sudo, y corre la configuración guiada.
#
#   sh install.sh               copia el programa, crea el comando "iaconector" y corre "iaconector setup"
#   sh install.sh --autostart   además corre "iaconector autostart on" (launchd en macOS, systemd --user en Linux)
#   sh install.sh --no-setup    no corre la configuración guiada
#   sh install.sh --dry-run     muestra lo que haría, sin cambiar nada
#
# Dónde queda:
#   macOS: ~/Library/Application Support/IAConector/app
#   Linux: ${XDG_DATA_HOME:-~/.local/share}/IAConector/app
#   Comando: ~/.local/bin/iaconector (o --bin-dir <carpeta>)
# Tu configuración (con el token del bot) la escribe "iaconector setup" en
# ~/Library/Application Support/IAConector/config.json (macOS) o ~/.config/IAConector/config.json (Linux).
# El bot escribe su log, rotado por tamaño, en <carpeta de datos>/IAConector/logs/iaconector.log. Con el arranque
# automático, "iaconector status", "iaconector restart" e "iaconector stop" lo manejan.
# Volver a correrlo actualiza la instalación sin tocar tu configuración. Para desinstalar: uninstall.sh.

set -eu

AUTOSTART=0
RUN_SETUP=1
DRY_RUN=0
APP_DIR=""
BIN_DIR="$HOME/.local/bin"
EXE_NAME="iaconector"
AGENT_LABEL="com.iaconector.agent"
UNIT_NAME="iaconector.service"

usage() {
    sed -n '2,17p' "$0" | sed 's/^# \{0,1\}//'
}

while [ $# -gt 0 ]; do
    case "$1" in
        --autostart) AUTOSTART=1 ;;
        --no-setup) RUN_SETUP=0 ;;
        --dry-run) DRY_RUN=1 ;;
        --app-dir) shift; APP_DIR="${1:?Falta la carpeta después de --app-dir}" ;;
        --bin-dir) shift; BIN_DIR="${1:?Falta la carpeta después de --bin-dir}" ;;
        -h|--help) usage; exit 0 ;;
        *) echo "No conozco la opción $1." >&2; usage >&2; exit 2 ;;
    esac
    shift
done

OS="$(uname -s)"
case "$OS" in
    Darwin) DATA_HOME="$HOME/Library/Application Support" ;;
    Linux) DATA_HOME="${XDG_DATA_HOME:-$HOME/.local/share}" ;;
    *) echo "Este instalador es para macOS y Linux. En Windows usa install.ps1." >&2; exit 1 ;;
esac
[ -n "$APP_DIR" ] || APP_DIR="$DATA_HOME/IAConector/app"
LOG_DIR="$DATA_HOME/IAConector/logs"

SOURCE_DIR="$(cd "$(dirname "$0")" && pwd)"
SOURCE_EXE="$SOURCE_DIR/$EXE_NAME"
TARGET_EXE="$APP_DIR/$EXE_NAME"
if [ ! -f "$SOURCE_EXE" ]; then
    echo "No encontré $EXE_NAME junto a este script ($SOURCE_DIR). Descomprime el paquete completo y vuelve a correrlo." >&2
    exit 1
fi

run() {
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[dry-run] $*"
    else
        "$@"
    fi
}

copy_files() {
    run mkdir -p "$APP_DIR"
    # Se copia a un temporal y se renombra: un bot corriendo sigue con su versión hasta que se reinicie.
    run cp "$SOURCE_EXE" "$TARGET_EXE.new"
    run chmod 755 "$TARGET_EXE.new"
    run mv -f "$TARGET_EXE.new" "$TARGET_EXE"
    for file in appsettings.json README.md config.example.json VERSION uninstall.sh; do
        if [ -f "$SOURCE_DIR/$file" ]; then
            run cp "$SOURCE_DIR/$file" "$APP_DIR/$file"
        fi
    done
    # Las bibliotecas de whisper.cpp con las que el bot transcribe las notas de voz.
    if [ -d "$SOURCE_DIR/runtimes" ]; then
        run rm -rf "$APP_DIR/runtimes"
        run cp -R "$SOURCE_DIR/runtimes" "$APP_DIR/runtimes"
    fi
    if [ "$OS" = "Darwin" ]; then
        # Un binario bajado del navegador queda en cuarentena, y en Apple Silicon tiene que estar firmado (aunque sea
        # con una firma local) para que macOS lo deje correr. Lo mismo vale para las bibliotecas de whisper.cpp.
        run xattr -d com.apple.quarantine "$TARGET_EXE" 2>/dev/null || true
        if [ -d "$APP_DIR/runtimes" ]; then
            run xattr -dr com.apple.quarantine "$APP_DIR/runtimes" 2>/dev/null || true
        fi
        if command -v codesign >/dev/null 2>&1; then
            run codesign --force --sign - "$TARGET_EXE" 2>/dev/null || echo "No pude firmar $TARGET_EXE; si macOS no lo deja abrir, autorízalo en Ajustes > Privacidad y seguridad."
            for library in "$APP_DIR"/runtimes/*/*.dylib; do
                if [ -f "$library" ]; then
                    run codesign --force --sign - "$library" 2>/dev/null || echo "No pude firmar $library: las notas de voz pueden quedar sin transcribir."
                fi
            done
        fi
    fi
    run mkdir -p "$BIN_DIR"
    run ln -sf "$TARGET_EXE" "$BIN_DIR/iaconector"
    echo "IAConector quedó en $APP_DIR y el comando en $BIN_DIR/iaconector."
}

# "iaconector autostart on" escribe el agente de launchd o la unidad de systemd --user y lo arranca: el mismo comando que
# usa la app de escritorio, así la definición vive en un solo lugar.
install_launchd() {
    run "$TARGET_EXE" autostart on
    echo "Arranque automático con launchd ($HOME/Library/LaunchAgents/$AGENT_LABEL.plist). Log: $LOG_DIR/iaconector.log"
}

install_systemd() {
    if ! command -v systemctl >/dev/null 2>&1; then
        echo "No encontré systemctl: no puedo dejarlo arrancando solo. Arráncalo con: iaconector" >&2
        AUTOSTART=0
        return 0
    fi
    run "$TARGET_EXE" autostart on
    echo "Arranque automático con systemd (${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user/$UNIT_NAME). Log: $LOG_DIR/iaconector.log"
    echo "Para que siga corriendo sin una sesión abierta: loginctl enable-linger \"$(id -un)\""
}

# Si el arranque automático ya estaba instalado, se vuelve a escribir (por si cambió su definición) y se reinicia con la
# versión nueva.
refresh_autostart_if_installed() {
    if [ "$OS" = "Darwin" ] && [ -f "$HOME/Library/LaunchAgents/$AGENT_LABEL.plist" ]; then
        AUTOSTART=1
        install_launchd
    elif [ "$OS" = "Linux" ] && [ -f "${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user/$UNIT_NAME" ]; then
        AUTOSTART=1
        install_systemd
    fi
}

copy_files

if [ "$RUN_SETUP" -eq 1 ]; then
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[dry-run] $TARGET_EXE setup"
    elif [ -r /dev/tty ]; then
        "$TARGET_EXE" setup < /dev/tty || echo "La configuración no terminó. Cuando quieras, córrela de nuevo con: iaconector setup"
    else
        echo "No hay una terminal para la configuración guiada. Córrela después con: iaconector setup"
    fi
fi

if [ "$AUTOSTART" -eq 1 ]; then
    case "$OS" in
        Darwin) install_launchd ;;
        Linux) install_systemd ;;
    esac
else
    refresh_autostart_if_installed
fi

echo
echo "Listo."
case ":$PATH:" in
    *":$BIN_DIR:"*) ;;
    *)
        echo "$BIN_DIR no está en tu PATH. Agrégalo a tu ~/.zshrc o ~/.bashrc:"
        echo "    export PATH=\"$BIN_DIR:\$PATH\""
        ;;
esac
if [ "$AUTOSTART" -eq 1 ]; then
    echo "El bot ya corre en segundo plano y vuelve solo al iniciar sesión. Para verlo: iaconector status"
else
    echo "Arranca el bot con: iaconector    (para que arranque solo, repite con --autostart)"
fi
echo "Para desinstalar: sh \"$APP_DIR/uninstall.sh\""
