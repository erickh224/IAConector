#!/bin/sh
# Desinstala IAConector de tu usuario en macOS o Linux.
#
#   sh uninstall.sh                  quita el arranque automático, el comando "iaconector" y la carpeta del programa
#   sh uninstall.sh --remove-config  además borra tu configuración (config.json, con el token del bot)
#   sh uninstall.sh --dry-run        muestra lo que haría, sin cambiar nada
#
# Los datos del bot (lo demás de la carpeta IAConector, fuera de app/) no se tocan.

set -eu

REMOVE_CONFIG=0
DRY_RUN=0
APP_DIR=""
BIN_DIR="$HOME/.local/bin"
AGENT_LABEL="com.iaconector.agent"
UNIT_NAME="iaconector.service"

while [ $# -gt 0 ]; do
    case "$1" in
        --remove-config) REMOVE_CONFIG=1 ;;
        --dry-run) DRY_RUN=1 ;;
        --app-dir) shift; APP_DIR="${1:?Falta la carpeta después de --app-dir}" ;;
        --bin-dir) shift; BIN_DIR="${1:?Falta la carpeta después de --bin-dir}" ;;
        -h|--help) sed -n '2,8p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "No conozco la opción $1." >&2; exit 2 ;;
    esac
    shift
done

OS="$(uname -s)"
case "$OS" in
    Darwin)
        DATA_HOME="$HOME/Library/Application Support"
        CONFIG_FILE="$HOME/Library/Application Support/IAConector/config.json"
        ;;
    Linux)
        DATA_HOME="${XDG_DATA_HOME:-$HOME/.local/share}"
        CONFIG_FILE="${XDG_CONFIG_HOME:-$HOME/.config}/IAConector/config.json"
        ;;
    *) echo "Este desinstalador es para macOS y Linux. En Windows usa uninstall.ps1." >&2; exit 1 ;;
esac
[ -n "$APP_DIR" ] || APP_DIR="$DATA_HOME/IAConector/app"
[ -z "${IACONECTOR_CONFIG:-}" ] || CONFIG_FILE="$IACONECTOR_CONFIG"

run() {
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[dry-run] $*"
    else
        "$@"
    fi
}

if [ "$OS" = "Darwin" ]; then
    plist="$HOME/Library/LaunchAgents/$AGENT_LABEL.plist"
    if [ -f "$plist" ]; then
        run launchctl bootout "gui/$(id -u)/$AGENT_LABEL" 2>/dev/null || run launchctl unload -w "$plist" 2>/dev/null || true
        run rm -f "$plist"
        echo "Quité el arranque automático ($plist)."
    fi
else
    unit="${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user/$UNIT_NAME"
    if [ -f "$unit" ]; then
        if command -v systemctl >/dev/null 2>&1; then
            run systemctl --user disable --now "$UNIT_NAME" || true
        fi
        run rm -f "$unit"
        if command -v systemctl >/dev/null 2>&1; then
            run systemctl --user daemon-reload || true
        fi
        echo "Quité el arranque automático ($unit)."
    fi
fi

if command -v pkill >/dev/null 2>&1; then
    run pkill -f "$APP_DIR/IAConector.Api" 2>/dev/null || true
fi

link="$BIN_DIR/iaconector"
if [ -L "$link" ]; then
    run rm -f "$link"
    echo "Quité el comando $link."
fi

if [ -d "$APP_DIR" ]; then
    run rm -rf "$APP_DIR"
    echo "Borré $APP_DIR."
fi

if [ "$REMOVE_CONFIG" -eq 1 ]; then
    if [ -f "$CONFIG_FILE" ]; then
        run rm -f "$CONFIG_FILE"
        echo "Borré tu configuración ($CONFIG_FILE)."
    fi
elif [ -f "$CONFIG_FILE" ]; then
    echo "Tu configuración sigue en $CONFIG_FILE (con --remove-config también se borra)."
fi
