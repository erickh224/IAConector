#!/bin/sh
# Instala IAConector para tu usuario en macOS o Linux, sin sudo, y corre la configuración guiada.
#
#   sh install.sh               copia el programa, crea el comando "iaconector" y corre "iaconector setup"
#   sh install.sh --autostart   además lo deja arrancando solo (launchd en macOS, systemd --user en Linux)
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
EXE_NAME="IAConector.Api"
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

write_file() {
    # write_file <ruta> <contenido>
    if [ "$DRY_RUN" -eq 1 ]; then
        echo "[dry-run] escribir $1:"
        printf '%s\n' "$2" | sed 's/^/    /'
    else
        printf '%s\n' "$2" > "$1"
    fi
}

xml_escape() {
    printf '%s' "$1" | sed -e 's/&/\&amp;/g' -e 's/</\&lt;/g' -e 's/>/\&gt;/g' -e 's/"/\&quot;/g'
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
    if [ "$OS" = "Darwin" ]; then
        # Un binario bajado del navegador queda en cuarentena, y en Apple Silicon tiene que estar firmado (aunque sea
        # con una firma local) para que macOS lo deje correr.
        run xattr -d com.apple.quarantine "$TARGET_EXE" 2>/dev/null || true
        if command -v codesign >/dev/null 2>&1; then
            run codesign --force --sign - "$TARGET_EXE" 2>/dev/null || echo "No pude firmar $TARGET_EXE; si macOS no lo deja abrir, autorízalo en Ajustes > Privacidad y seguridad."
        fi
    fi
    run mkdir -p "$BIN_DIR"
    run ln -sf "$TARGET_EXE" "$BIN_DIR/iaconector"
    echo "IAConector quedó en $APP_DIR y el comando en $BIN_DIR/iaconector."
}

install_launchd() {
    agents="$HOME/Library/LaunchAgents"
    plist="$agents/$AGENT_LABEL.plist"
    domain="gui/$(id -u)"
    content="<?xml version=\"1.0\" encoding=\"UTF-8\"?>
<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">
<plist version=\"1.0\">
<dict>
  <key>Label</key><string>$AGENT_LABEL</string>
  <key>ProgramArguments</key><array><string>$(xml_escape "$TARGET_EXE")</string></array>
  <key>WorkingDirectory</key><string>$(xml_escape "$APP_DIR")</string>
  <key>EnvironmentVariables</key><dict><key>PATH</key><string>$(xml_escape "$PATH")</string></dict>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
  <key>ThrottleInterval</key><integer>30</integer>
</dict>
</plist>"
    run mkdir -p "$agents" "$LOG_DIR"
    write_file "$plist" "$content"
    run launchctl bootout "$domain/$AGENT_LABEL" 2>/dev/null || true
    if ! run launchctl bootstrap "$domain" "$plist" 2>/dev/null; then
        run launchctl load -w "$plist"
    fi
    echo "Arranque automático con launchd ($plist). Log: $LOG_DIR/iaconector.log"
}

systemd_quote() {
    printf '"%s"' "$(printf '%s' "$1" | sed -e 's/\\/\\\\/g' -e 's/"/\\"/g' -e 's/%/%%/g')"
}

install_systemd() {
    if ! command -v systemctl >/dev/null 2>&1; then
        echo "No encontré systemctl: no puedo dejarlo arrancando solo. Arráncalo con: iaconector" >&2
        AUTOSTART=0
        return 0
    fi
    units="${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user"
    unit="$units/$UNIT_NAME"
    content="[Unit]
Description=IAConector (Telegram con tus sesiones de herdr)
After=network-online.target

[Service]
ExecStart=$(systemd_quote "$TARGET_EXE")
WorkingDirectory=$(systemd_quote "$APP_DIR")
Environment=$(systemd_quote "PATH=$PATH")
Restart=always
RestartSec=30
StandardOutput=null
StandardError=journal

[Install]
WantedBy=default.target"
    run mkdir -p "$units"
    write_file "$unit" "$content"
    run systemctl --user daemon-reload
    run systemctl --user enable "$UNIT_NAME"
    run systemctl --user restart "$UNIT_NAME"
    echo "Arranque automático con systemd ($unit). Log: $LOG_DIR/iaconector.log"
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
