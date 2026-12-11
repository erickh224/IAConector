# IAConector

Maneja tus sesiones de Claude Code en herdr desde Telegram: cada sesión tiene su tema en un grupo, con sus permisos,
preguntas y respuestas. Este paquete trae el programa listo para usar: no necesitas instalar .NET.

Antes de empezar, ten instalados [herdr](https://herdr.dev) y Claude Code (con la sesión iniciada en `claude`).

## Windows

1. Descomprime `iaconector-win-x64.zip`.
2. En esa carpeta, abre PowerShell y corre:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
   ```

3. Sigue las preguntas (token del bot, un mensaje en tu grupo, tu carpeta de repos). Al terminar, abre una terminal
   nueva, corre `iaconector` y escribe `/ayuda` en el tema General de tu grupo.

## macOS y Linux

1. Descomprime el paquete de tu equipo: `tar -xzf iaconector-osx-arm64.tar.gz` (Mac con Apple Silicon),
   `iaconector-osx-x64` (Mac con Intel), `iaconector-linux-x64` o `iaconector-linux-arm64`.
2. Corre el instalador:

   ```sh
   sh iaconector-*/install.sh
   ```

3. Sigue las preguntas. Al terminar, corre `iaconector` y escribe `/ayuda` en el tema General de tu grupo.

## Que arranque solo

Agrega `-Autostart` (Windows) o `--autostart` (macOS y Linux) al instalador. Queda corriendo en segundo plano y vuelve
solo al iniciar sesión o si se cae: con el Programador de tareas en Windows, launchd en macOS y systemd en Linux. Sin
esa opción no se instala nada que arranque solo.

## Dónde queda cada cosa

| | Windows | macOS | Linux |
|---|---|---|---|
| Programa | `%LOCALAPPDATA%\Programs\IAConector` | `~/Library/Application Support/IAConector/app` | `~/.local/share/IAConector/app` |
| Tu configuración | `%APPDATA%\IAConector\config.json` | `~/Library/Application Support/IAConector/config.json` | `~/.config/IAConector/config.json` |
| Comando | `iaconector` (en tu PATH) | `~/.local/bin/iaconector` | `~/.local/bin/iaconector` |

Tu configuración guarda el token del bot: no la compartas. En macOS y Linux solo tu usuario puede leerla. Para cambiar
algo, corre de nuevo `iaconector setup` (mantiene lo que no cambies) o edita el archivo; `config.example.json` muestra
su forma. Los valores por defecto están en `appsettings.json`, junto al programa.

## Desinstalar

- Windows: `powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\IAConector\uninstall.ps1"`
- macOS: `sh ~/Library/Application\ Support/IAConector/app/uninstall.sh`
- Linux: `sh ~/.local/share/IAConector/app/uninstall.sh`

Tu configuración se conserva; agrega `-RemoveConfig` o `--remove-config` para borrarla también.
