# IAConector

Maneja tus sesiones de Claude Code en herdr desde Telegram: cada sesión tiene su tema en un grupo, con sus permisos,
preguntas y respuestas. Este paquete trae el programa listo para usar: no necesitas instalar .NET.

Antes de empezar, ten instalados [herdr](https://herdr.dev) y Claude Code (con la sesión iniciada en `claude`).

## Windows

1. Descomprime `iaconector-win-x64.zip`: deja una carpeta `iaconector-win-x64`.
2. En esa carpeta, abre PowerShell y corre:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
   ```

3. Sigue las preguntas (token del bot, un mensaje en tu grupo, tu carpeta de repos). Al terminar, abre una terminal
   nueva, corre `iaconector` y escribe `/ayuda` en el tema General de tu grupo.

`-InstallPath <carpeta>` instala en otra carpeta, `-NoSetup` se salta las preguntas y `-WhatIf` muestra lo que haría
sin cambiar nada.

## macOS y Linux

1. Descomprime el paquete de tu equipo: `tar -xzf iaconector-osx-arm64.tar.gz` (Mac con Apple Silicon),
   `iaconector-osx-x64` (Mac con Intel), `iaconector-linux-x64` o `iaconector-linux-arm64`.
2. Corre el instalador:

   ```sh
   sh iaconector-*/install.sh
   ```

3. Sigue las preguntas. Al terminar, corre `iaconector` y escribe `/ayuda` en el tema General de tu grupo.

`--app-dir <carpeta>` deja el programa en otra carpeta, `--bin-dir <carpeta>` deja el comando en otra (por defecto
`~/.local/bin`), `--no-setup` se salta las preguntas, `--dry-run` muestra lo que haría sin cambiar nada y `-h` lista
las opciones.

## Que arranque solo

Agrega `-Autostart` (Windows) o `--autostart` (macOS y Linux) al instalador, o corre `iaconector autostart on` cuando
quieras. Queda corriendo en segundo plano y vuelve solo al iniciar sesión o si se cae: con el Programador de tareas y un
supervisor que lo relanza en segundos en Windows, launchd en macOS y systemd en Linux. Sin eso no se instala nada que
arranque solo.

- `iaconector status`: la versión, si está corriendo, si hay supervisor, si arranca solo y las últimas líneas del log.
- `iaconector restart` y `iaconector stop`: lo reinician o lo detienen de verdad, supervisor incluido (`--dry-run`
  muestra qué harían).
- `iaconector autostart on`, `off` y `status`: activa, quita o revisa el arranque automático (`--dry-run` muestra la
  definición sin instalarla).
- `iaconector notify <tema|general> "<texto>"`: te manda un aviso al tema de una sesión o al General, desde un script.
- `iaconector --version`: la versión instalada.

## Dónde queda cada cosa

| | Windows | macOS | Linux |
|---|---|---|---|
| Programa | `%LOCALAPPDATA%\Programs\IAConector` | `~/Library/Application Support/IAConector/app` | `${XDG_DATA_HOME:-~/.local/share}/IAConector/app` |
| Tu configuración | `%APPDATA%\IAConector\config.json` | `~/Library/Application Support/IAConector/config.json` | `${XDG_CONFIG_HOME:-~/.config}/IAConector/config.json` |
| Comando | `iaconector` (en tu PATH) | `~/.local/bin/iaconector` | `~/.local/bin/iaconector` |
| Log (rota a los 5 MB, guarda 5) | `%LOCALAPPDATA%\IAConector\logs` | `~/Library/Application Support/IAConector/logs` | `${XDG_DATA_HOME:-~/.local/share}/IAConector/logs` |

Tu configuración guarda el token del bot: no la compartas. En macOS y Linux solo tu usuario puede leerla. Para cambiar
algo, corre de nuevo `iaconector setup` (mantiene lo que no cambies) o edita el archivo; `config.example.json` muestra
su forma. Los valores por defecto están en `appsettings.json`, junto al programa.

## Actualizar

Consigue el paquete nuevo y corre el instalador otra vez. Hoy no hay versiones en la página de Releases: el paquete se
arma con `scripts/publish.ps1` o `scripts/publish.sh` del repo, y Releases llegará con el primer tag `v*`.
`SHA256SUMS` trae el hash de cada paquete.

Reinstalar conserva tu configuración y vuelve a correr la configuración guiada (salvo con `-NoSetup` o `--no-setup`):

- Windows: detiene el bot que corre desde la carpeta del programa. Si la tarea `IAConector-app` existe y corre el
  `iaconector.exe` de esa carpeta, la vuelve a registrar y arranca el bot con la versión nueva. Si no existe, o corre
  otra instalación (la app de escritorio), no la toca y el bot queda detenido: arráncalo con `iaconector`. Con
  `-Autostart` la tarea pasa a esta carpeta aunque fuera de otra instalación, y lo avisa.
- macOS y Linux: reemplaza el programa sin detener el bot. Con arranque automático lo reinicia con la versión nueva;
  sin él, el bot que corría sigue con la versión vieja hasta que lo reinicies.

## Desinstalar

- Windows: `powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\IAConector\uninstall.ps1"`
- macOS: `sh ~/Library/Application\ Support/IAConector/app/uninstall.sh`
- Linux: `sh "${XDG_DATA_HOME:-$HOME/.local/share}/IAConector/app/uninstall.sh"`

Tu configuración se conserva; agrega `-RemoveConfig` o `--remove-config` para borrarla también.

En Windows, `uninstall.ps1` borra la tarea `IAConector-app` solo si corre el `iaconector.exe` de esta carpeta. Si el
arranque automático lo activó la app de escritorio (la tarea corre `%LOCALAPPDATA%\IAConectorApp\current\iaconector.exe`),
la deja y lo avisa.
