# Instalación y configuración

La forma corta: descargas el paquete de tu sistema, corres el instalador y le hablas al bot. No necesitas .NET ni
configurar una base de datos (es un archivo local que IAConector crea solo). Más abajo está la
[instalación manual desde el código](#instalación-manual-desde-el-código), para desarrollar o ajustar todo a mano.

**Antes de empezar**, ten instalados [herdr](https://herdr.dev) y Claude Code (con la sesión iniciada en `claude`), y
una cuenta de Telegram.

## Windows

1. **Descarga** `iaconector-win-x64.zip` y descomprímelo.
2. **Instala**: en esa carpeta abre PowerShell y corre

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
   ```

3. **Habla con el bot**: responde las preguntas de la configuración guiada; al terminar, abre una terminal nueva, corre
   `iaconector` y escribe `/ayuda` en el tema General de tu grupo.

## macOS

1. **Descarga** `iaconector-osx-arm64.tar.gz` (Apple Silicon) o `iaconector-osx-x64.tar.gz` (Intel) y descomprímelo:
   `tar -xzf iaconector-osx-arm64.tar.gz`.
2. **Instala**: `sh iaconector-osx-arm64/install.sh`
3. **Habla con el bot**: responde las preguntas; al terminar corre `iaconector` y escribe `/ayuda` en el tema General.

## Linux

1. **Descarga** `iaconector-linux-x64.tar.gz` (o `iaconector-linux-arm64.tar.gz`) y descomprímelo:
   `tar -xzf iaconector-linux-x64.tar.gz`.
2. **Instala**: `sh iaconector-linux-x64/install.sh`
3. **Habla con el bot**: responde las preguntas; al terminar corre `iaconector` y escribe `/ayuda` en el tema General.

## Qué hace el instalador

- Copia el programa a una carpeta de tu usuario (sin administrador ni `sudo`) y crea el comando `iaconector`:

  | | Programa | Comando |
  |---|---|---|
  | Windows | `%LOCALAPPDATA%\Programs\IAConector` | `iaconector`, en el PATH de tu usuario |
  | macOS | `~/Library/Application Support/IAConector/app` | `~/.local/bin/iaconector` |
  | Linux | `~/.local/share/IAConector/app` | `~/.local/bin/iaconector` |

  Si `~/.local/bin` no está en tu PATH, el instalador te dice qué línea agregar a tu `~/.zshrc` o `~/.bashrc`. En macOS
  le quita la cuarentena al programa y lo firma localmente, para que el sistema lo deje correr.
- Corre `iaconector setup`, la configuración guiada (`-NoSetup` / `--no-setup` se la salta).
- No instala nada que arranque solo, salvo que lo pidas (ver [Arranque automático](#arranque-automático-opcional)).

`-WhatIf` (Windows) o `--dry-run` (macOS y Linux) muestran lo que haría sin cambiar nada.

## La configuración guiada (`iaconector setup`)

1. Revisa que `herdr` y `claude` estén en el PATH y guarda su ruta completa, para que el bot los encuentre aunque
   arranque solo (launchd, systemd y el Programador de tareas no siempre ven el PATH de tu terminal).
2. Te pide el **token del bot**: en Telegram abre **@BotFather**, envía `/newbot` y copia el token. Lo valida con
   Telegram antes de seguir.
3. Te pide crear un **grupo con temas**: crea un grupo, agrega al bot, activa **Temas** en la configuración del grupo,
   haz al bot administrador con el permiso **Gestionar temas** y escribe cualquier mensaje en el grupo. De ese mensaje
   saca tu id de usuario (quedas como owner) y el del grupo. Si prefieres solo el chat privado, escríbele directo al bot.
4. Te pregunta la **carpeta de trabajo**: el bot solo ve y abre sesiones de herdr dentro de ella.
5. Te pregunta **a qué sesiones puede escribir** el bot (delegarles tareas, cerrarlas, cambiarles el modo): ninguna por
   ahora, todas (`*`) o los nombres de pestaña que indiques. Mirarlas siempre puede. Si repites el setup, Enter mantiene
   las que ya tenías y `-` las quita todas.
6. Te pregunta el **nombre de tu asistente central** (por ejemplo Hermes; `controlador` por defecto): una pestaña de
   herdr con Claude Code que el bot mantiene siempre abierta en tu carpeta de trabajo, con su tema en Telegram, para
   pedirle lo que no tiene comando. `-` lo deja apagado.
7. Opcional: la **llave de la API de Anthropic**, para conversar con Claude en el chat sin pasar por una sesión de herdr.

Guarda todo en tu archivo de configuración de usuario, que el bot lee al arrancar:

| Sistema | Archivo |
|---------|---------|
| Windows | `%APPDATA%\IAConector\config.json` |
| macOS | `~/Library/Application Support/IAConector/config.json` |
| Linux | `~/.config/IAConector/config.json` (o `$XDG_CONFIG_HOME/IAConector`) |

Lleva el token del bot: no lo compartas. En macOS y Linux queda con permisos `600` (solo tu usuario lo lee). El setup
nunca escribe el token en un log. Para cambiar algo, vuelve a correr `iaconector setup`: propone lo que ya tienes y no
borra las claves que hayas agregado a mano. La variable `IACONECTOR_CONFIG` apunta a otro archivo, y
`iaconector setup --config <ruta>` escribe en otro.

> Si el setup dice que otro programa está leyendo los mensajes del bot, es que IAConector ya está corriendo (o el bot
> tiene un webhook): detenlo y reintenta.

## Arranque automático (opcional)

Para que el bot quede corriendo en segundo plano y vuelva solo al iniciar sesión o si se cae, agrega `-Autostart`
(Windows) o `--autostart` (macOS y Linux) al instalador:

| Sistema | Cómo queda | Log |
|---------|-----------|-----|
| Windows | Tarea programada `IAConector-app` de tu usuario: al iniciar sesión, al desbloquear, al despertar y cada 15 min si se cayó | `%LOCALAPPDATA%\IAConector\logs\iaconector-app.log` |
| macOS | Agente de launchd `com.iaconector.agent` (`~/Library/LaunchAgents`), que lo relanza si termina | `~/Library/Application Support/IAConector/logs/iaconector.log` |
| Linux | Unidad `iaconector.service` de `systemd --user`, con `Restart=always` | `journalctl --user -u iaconector -f` |

En Linux, para que siga corriendo sin una sesión abierta: `loginctl enable-linger $USER`.

## Actualizar

Descarga el paquete nuevo y corre el instalador otra vez: reemplaza el programa (si el bot corría desde ahí, lo detiene
o lo reinicia) y conserva tu configuración.

## Desinstalar

| Sistema | Comando |
|---------|---------|
| Windows | `powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\IAConector\uninstall.ps1"` |
| macOS | `sh ~/Library/Application\ Support/IAConector/app/uninstall.sh` |
| Linux | `sh ~/.local/share/IAConector/app/uninstall.sh` |

Quita el arranque automático, el comando, el PATH y la carpeta del programa. Tu configuración se conserva; con
`-RemoveConfig` / `--remove-config` también se borra.

## Armar los paquetes

Desde la raíz del repo, con el SDK de .NET 10:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Package                      # todos
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Package -Runtime win-x64,linux-x64
```

```sh
sh scripts/publish.sh                     # todos, en macOS o Linux
sh scripts/publish.sh osx-arm64 --dist /tmp/dist
```

Deja en `dist/` un `iaconector-<runtime>.zip` (Windows) o `.tar.gz` (macOS y Linux) por runtime: `win-x64`,
`osx-arm64`, `osx-x64`, `linux-x64` y `linux-arm64`. Cada uno trae un ejecutable autocontenido de un solo archivo
(~50 MB comprimido, sin necesidad de .NET en el equipo de destino), `appsettings.json` (la plantilla, sin credenciales),
el instalador, el desinstalador, un README y `config.example.json`. Nunca copia los appsettings de tu carpeta del
proyecto. Desde Windows el `.tar.gz` sale sin permisos de ejecución: el instalador se los pone.

---

# Instalación manual desde el código

Para desarrollar o dejarlo corriendo desde el repo: bot de Telegram, grupo con temas, permisos y appsettings. El
supervisor y la tarea programada de esta parte son de Windows; en macOS y Linux corre `dotnet run` o usa el instalador.
Ningún paso necesita subir credenciales al repo.

## 1. Requisitos

| Herramienta | Para qué | ¿Obligatoria? |
|-------------|----------|---------------|
| .NET 10 SDK | Compilar y correr la API | Sí |
| Cuenta de Telegram | Crear el bot y usarlo | Sí, si usas Telegram |
| Llave de la API de Anthropic | Chat normal con Claude | Sí |
| Claude Code CLI con sesión iniciada | Modo agente (`/agente on`) | Opcional |
| herdr | Ver y manejar sesiones de agentes | Opcional |
| Node.js (`npx`) | Servidores MCP locales como filesystem | Opcional |
| Llave de OpenAI | Transcribir notas de voz | Opcional |

## 2. Base de datos

No hay que instalar nada. Todo (accesos, temas, cola de trabajos, historial) vive en un archivo SQLite que la API
crea al primer arranque y actualiza sola en cada versión nueva (migraciones automáticas). Por defecto está en la
carpeta de datos del usuario:

| Sistema | Archivo |
|---------|---------|
| Windows | `%LOCALAPPDATA%\IAConector\iaconector.db` |
| macOS | `~/Library/Application Support/IAConector/iaconector.db` |
| Linux | `~/.local/share/IAConector/iaconector.db` |

Para guardarlo en otro lado, usa `Database:Path` (una ruta relativa se toma desde esa misma carpeta). Al arrancar,
el log dice qué archivo abrió. Junto a él aparecen `iaconector.db-wal` e `iaconector.db-shm`: son parte de la base
mientras la API corre, no los borres. En macOS y Linux, la base nueva queda legible solo
para tu usuario.

**Respaldo:** con la API detenida, copia los tres archivos (o solo `iaconector.db` si los otros dos ya no están).

**Retención:** cada hora se borran el historial de chat, las sesiones del asistente ya cerradas con sus mensajes, los
trabajos terminados, la auditoría de tools y los logs de más de `Retention:Days` días (7 por defecto; `0` no borra
nada). Nunca se borra lo que el bot necesita para funcionar: usuarios, accesos (personas, identidades, grupos), temas
de sesiones, delegaciones en curso, marcas de transcript, conectores MCP ni el estado del modo agente.

## 3. Crear el bot de Telegram

1. En Telegram abre **@BotFather** y envía `/newbot`.
2. Elige un nombre visible y un usuario que termine en `bot` (por ejemplo `MiConectorBot`).
3. BotFather te entrega el **token** (`123456789:AA...`). Guárdalo: va en `Telegram:BotToken` y no se comparte.
4. Opcional, en BotFather:
   - `/setjoingroups` → **Enable**, si vas a usar el modo Forum.
   - No hace falta `/setcommands`: el bot publica su menú de comandos al arrancar (en todos los chats y en el
     grupo de temas; ahí solo los que responde dentro de un tema, para no tapar los de Claude Code como `/mcp`.
     `/estado`, `/mcp` y `/agente` se escriben igual en General y salen en `/ayuda`).

### Tu id de usuario

El bot autoriza por `from.id` numérico, nunca por @usuario. Para saber el tuyo:

- Corre `dotnet run --project IAConector.Api -- setup` (la configuración guiada lo detecta, junto con el id del grupo,
  y lo guarda en tu config.json de usuario), o
- escríbele a **@userinfobot**, o
- con la API **apagada**, envíale un mensaje a tu bot y abre
  `https://api.telegram.org/bot<TOKEN>/getUpdates`; el número está en `message.from.id`.

> Mientras la API corre en modo polling, `getUpdates` desde el navegador falla con 409: detén la API antes.

## 4. Grupo con temas (modo Forum, opcional)

El modo Forum suma un supergrupo donde el tema **General** es la vista global y **cada sesión de herdr tiene su
propio tema**. El chat privado con el bot sigue funcionando.

1. Crea un grupo nuevo en Telegram y agrega al bot.
2. En la configuración del grupo activa **Temas** (Topics). Telegram lo convierte en supergrupo.
3. Haz al bot **administrador** con estos permisos:

| Permiso | Para qué | ¿Necesario? |
|---------|----------|-------------|
| Gestionar temas | Crear, renombrar, cerrar y reabrir temas | Sí |
| Eliminar mensajes | Borrar temas cuando `ForumOnSessionClosed` es `Delete` | Solo con `Delete` |
| Fijar mensajes | Fijar avisos | No |

   Como administrador, el bot recibe todos los mensajes del grupo; no hace falta tocar el modo privacidad.
4. Obtén el **chat_id del grupo**: con la API apagada, escribe algo en el grupo y abre `getUpdates` como en el
   paso 3. El id está en `message.chat.id` y **empieza con `-100`**.
5. Quién puede escribir en el grupo: los owners de `ChatAccess` más los ids que pongas en
   `Telegram:ForumAllowedUserIds`. El grupo se autoriza por su chat_id; no hace falta agregarlo a `ChatAccess:Conversations`.

## 5. Configuración (appsettings)

`IAConector.Api/appsettings.template.json` trae **todas** las claves sin credenciales. Cópialo:

```powershell
cd IAConector.Api
Copy-Item appsettings.template.json appsettings.Development.json   # para correr en tu PC
Copy-Item appsettings.template.json appsettings.Production.json    # solo si vas a desplegar
```

Esos archivos están en `.gitignore`: quedan en tu máquina y **no se suben**.

Además, la API lee tu archivo de configuración de usuario, el que escribe la configuración guiada
(`%APPDATA%\IAConector\config.json` en Windows; ver [La configuración guiada](#la-configuración-guiada-iaconector-setup)).
Va justo después de `appsettings.json`: pisa sus valores, pero `appsettings.<Entorno>.json`, las variables de entorno
y la línea de comandos lo pisan a él. Con `dotnet run` desde `IAConector.Api` lee los appsettings de esa carpeta; el
programa instalado, los de su propia carpeta, aunque lo lances desde otra.

### Mínimo para que funcione

| Clave | Valor |
|-------|-------|
| `Anthropic:ApiKey` | Tu llave de Anthropic |
| `Telegram:Enabled` | `true` |
| `Telegram:BotToken` | El token de BotFather |
| `Telegram:BotUsername` | El usuario del bot, sin `@` |
| `ChatAccess:Owners` | Tú, como primer administrador (ver abajo) |

```json
"ChatAccess": {
  "Owners": [
    { "Channel": "Telegram", "ExternalUserId": "<tu from.id>", "DisplayName": "Tu nombre" }
  ]
}
```

Sin owners nadie puede usar el bot: el acceso es cerrado por defecto.

### Modo Forum

```json
"Telegram": {
  "Mode": "Forum",
  "ForumChatId": "-100XXXXXXXXXX",
  "ForumAllowedUserIds": [],
  "WorkspaceNames": {},
  "ForumOnSessionClosed": "Close",
  "SessionMissingSecondsBeforeClose": 60,
  "SessionMissingCyclesBeforeClose": 2,
  "TopicStatusIcons": { "Enabled": true, "Working": "⚡", "Blocked": "❗", "Done": "✅", "Idle": "💬" }
}
```

| Clave | Qué hace |
|-------|----------|
| `ForumChatId` | chat_id del supergrupo (empieza con `-100`) |
| `ForumAllowedUserIds` | Otros `from.id` que pueden escribir en el grupo |
| `WorkspaceNames` | Opcional: renombrar workspaces de herdr (`"w3": "Soportes"`). Sin entrada se usa el nombre que da herdr |
| `ForumOnSessionClosed` | `Close` conserva el tema y lo reabre si la sesión vuelve; `Delete` lo borra (irreversible) |
| `SessionMissingSecondsBeforeClose` | Segundos que una sesión debe faltar antes de cerrar su tema (60 por defecto) |
| `SessionMissingCyclesBeforeClose` | Además, revisiones seguidas (cada ~5 s) en que debe faltar (mínimo 2) |
| `TopicStatusIcons` | Ícono del tema según el estado del agente: trabajando, esperando, terminó, quieto. Cada valor es un emoji de los que Telegram admite para temas o su `custom_emoji_id`. Vacío: ese estado no cambia el ícono y queda el último puesto. `Enabled: false` lo apaga y los temas conservan el ícono que tenían |

Los temas se llaman `<workspace> · <pestaña>` y se ajustan solos si cambias nombres en herdr.

### Opcionales

| Sección | Para qué |
|---------|----------|
| `OpenAiSpeech:ApiKey` | Transcribir notas de voz |
| `Herdr` | `Enabled: true` para `/sesiones`, `/leer`, `/modo`, delegar tareas y avisos de actividad. `AllowedRootPath` limita las carpetas. Por defecto (`WritableMode: Names` con la lista vacía) el bot solo mira las sesiones: para escribirles, pon sus nombres en `WritableSessionNames` o usa `WritableMode: All` |
| `AgentMode` / `ClaudeCode` | Modo agente: carpeta de trabajo, modo de permisos (`auto`), timeout y ruta del ejecutable `claude` |
| `Mcp:Servers` | Conectores remotos. Sin `AuthorizationToken` se conectan por OAuth con `/mcp connect <nombre>`, que necesita `Mcp:PublicBaseUrl` alcanzable desde el navegador (`http://localhost:5180` si lo abres en la misma máquina). El puerto se abre solo mientras esa conexión espera |
| `Mcp:Local` | Servidores locales por stdio: `Name`, `Command`, `Args`, `Enabled` |
| `LocalKnowledge` | `RootPath` con la carpeta de documentos que el bot puede leer y enviar |
| `ToolPolicy` | Reglas `allow` / `ask` / `deny` por nombre de tool (admite `*`) |
| `WhatsApp` / `GoogleChat` | Otros canales; necesitan URL pública para el webhook: un túnel (cloudflared, ngrok) o un proxy inverso hacia `http://127.0.0.1:5180`. Con ellos apagados y Telegram por polling, la app no abre ningún puerto (ver `Http` en [APP-SETTINGS.md](APP-SETTINGS.md)) |

Detalle de cada clave: [APP-SETTINGS.md](APP-SETTINGS.md) y los comentarios de las clases `*Options` del código.

## 6. Primer arranque

```powershell
dotnet build IAConector.sln
dotnet test IAConector.sln
dotnet run --project IAConector.Api --launch-profile http
```

En el log debe aparecer:

- `Telegram polling started.`
- con Forum: `Telegram en modo Forum: grupo de temas -100...`
- si un conector MCP no tiene credenciales: un aviso y no se usa hasta conectarlo.

Corre **una sola instancia**: al arrancar, la API toma un candado (`iaconector.lock` en `%LOCALAPPDATA%\IAConector`;
en macOS, `~/Library/Application Support/IAConector`; en Linux, `~/.local/share/IAConector`).
Si ya hay otra corriendo, la nueva escribe `Ya hay otra instancia de IAConector corriendo (PID …)` y sale con
**código 3** sin arrancar nada. Para ver cuál es: `tasklist | findstr IAConector`. El candado lo suelta Windows
cuando el proceso termina, aunque muera de golpe, así que no hay que borrar nada a mano (en macOS y Linux, igual).

## 7. Arranque automático desde el repo (Windows)

Esto es para correr el bot desde el código. Si lo instalaste con el paquete, usa `-Autostart` del instalador
([arriba](#arranque-automático-opcional)); la tarea `IAConector-app` del instalador es otra y no choca con esta.

Para que el bot vuelva solo si se cae, si Windows lo mata o si el PC se suspende, registra la tarea programada
`IAConector`. Desde la raíz del repo:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-autostart.ps1
```

- Es una tarea **de tu usuario**: no pide permisos de administrador y corre solo con tu sesión abierta.
- Corre `scripts\supervisor.ps1` sin ventana. Se dispara al iniciar sesión, al desbloquear el PC, al volver de
  suspensión o hibernación, y cada 15 min desde el momento en que la instalas (no hace falta cerrar sesión). Si
  ya está corriendo, el disparo no hace nada, y el supervisor también es de instancia única: nunca quedan dos.
- Qué corre el supervisor, en este orden:
  1. con `-ExePath`, ese ejecutable;
  2. si no, la versión publicada con `scripts\publish.ps1` (`%LOCALAPPDATA%\IAConector\app\IAConector.Api.exe`, u
     otra carpeta con `-PublishedAppPath`), si existe (ver
     [Publicar y reiniciar](#publicar-y-reiniciar-tras-un-cambio-de-código));
  3. si no hay versión publicada, o si instalas con `-UseDotnetRun`, `dotnet run --project IAConector.Api
     --launch-profile http`, que compila en cada arranque.

  Con `-NoStart` registra la tarea sin arrancarla.
- Si el bot termina, lo relanza: espera 5 s, y el doble cada vez que vuelve a caerse, hasta 5 min. Si alcanzó a
  estar arriba 10 min, la espera vuelve a 5 s.
- Si el bot se cae (sale con un código distinto de 0) 3 veces en 2 min, o si `dotnet run` no compila, el
  supervisor deja una línea `ALERTA` en el log y sigue reintentando. Los reinicios que pide `publish.ps1 -Restart`
  no cuentan como caídas.
- Si otra instancia tiene el candado (o el bot sale con **código 3**), el supervisor **queda en reserva**: revisa
  el candado cada 60 s, sin lanzar nada, y arranca el bot apenas se libera. Si el otro bot se cae, el de la tarea
  toma su lugar en un minuto como máximo.

Si ya tienes un bot levantado a mano al instalarla, ese sigue y el supervisor queda en reserva.

Si prefieres no usar la tarea, corre el supervisor en una terminal propia (por ejemplo, una pestaña de herdr),
no como tarea de fondo de Claude Code: esas las puede matar el limpiador de memoria.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\supervisor.ps1
```

### Logs

Todo queda en `%LOCALAPPDATA%\IAConector\logs\iaconector.log`: la salida del bot y las líneas `[supervisor]`
(cuándo lo lanzó, con qué código terminó y cuánto espera para relanzarlo). Pasados 10 MB se rota a
`iaconector.log.1`, también con el bot corriendo. El supervisor es el único que escribe ese archivo: lo que lance
el bot (`claude`, servidores MCP, herdr) no lo hereda, así que si algo queda vivo tras una caída no traba el
relanzamiento. Si otro programa tiene el log tomado, el supervisor escribe en `iaconector-<fecha>-<hora>.log`, en
la misma carpeta. Para seguirlo en vivo:

```powershell
Get-Content "$env:LOCALAPPDATA\IAConector\logs\iaconector.log" -Tail 50 -Wait
```

### Detener el bot

Baja el supervisor con todo su árbol (`dotnet` e `IAConector.Api`):

```powershell
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
  Where-Object CommandLine -like '*supervisor.ps1*' |
  ForEach-Object { taskkill /PID $_.ProcessId /T /F }
```

Eso lo apaga solo hasta el próximo disparo de la tarea (15 min como máximo). Para que no vuelva a levantarse,
desactiva la tarea antes de bajarlo y actívala cuando quieras retomarlo:

```powershell
Disable-ScheduledTask -TaskName IAConector
Enable-ScheduledTask -TaskName IAConector
Start-ScheduledTask -TaskName IAConector
```

`Stop-ScheduledTask -TaskName IAConector` también detiene la tarea; si después `tasklist | findstr IAConector`
sigue mostrando el bot, bájalo con el comando de arriba.

### Publicar y reiniciar tras un cambio de código

Lo recomendado es que el supervisor corra una versión publicada: arranca más rápido y, si el código nuevo no
compila, el bot sigue con la versión que tenía en vez de quedar caído. Desde la raíz del repo:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Restart
```

- Compila `IAConector.Api` en Release en `%LOCALAPPDATA%\IAConector\app.building` y, solo si sale bien, la deja
  lista en `app.next`. Si la compilación falla, no cambia nada y te muestra el error: el bot sigue con su versión y,
  si ya había una versión esperando en `app.next`, esa sigue lista.
- Si ningún bot corre desde `%LOCALAPPDATA%\IAConector\app`, la versión nueva reemplaza a la anterior de inmediato. Si
  hay uno corriendo, `-Restart` lo baja y el supervisor lo relanza en 5 s con la versión nueva; ese reinicio no
  cuenta como caída ni alarga la espera. Sin `-Restart`, la versión nueva espera y el supervisor la aplica la
  próxima vez que lance el bot. Si no hay supervisor corriendo, `-Restart` no baja el bot (nadie lo volvería a
  levantar) y te avisa.
- La versión anterior queda en `%LOCALAPPDATA%\IAConector\app.old`. El log del supervisor dice qué versión aplicó
  (commit y fecha).
- La publicación copia los `appsettings` de `IAConector.Api`: si cambias la configuración, vuelve a publicar.
- La primera vez, si el bot corría con `dotnet run`, el script te indica cómo bajarlo para que el supervisor pase
  a la versión publicada.

Para volver a la versión anterior: desactiva la tarea y baja el supervisor (arriba), cambia el nombre de `app.old`
a `app` (y el de la `app` mala a otro) y vuelve a activar y arrancar la tarea.

Si prefieres que el supervisor compile en cada arranque, instala la tarea con `-UseDotnetRun` (o borra la carpeta
`app`) y reinicia bajando **solo** el bot; el supervisor corre otra vez `dotnet run`, que compila los cambios:

```powershell
Stop-Process -Name IAConector.Api
```

No corras `dotnet run` a mano mientras la tarea esté activa: compite con el supervisor. Si el supervisor gana, el
tuyo sale con código 3 o falla al compilar porque `IAConector.Api.exe` está en uso; si ganas tú, el supervisor
queda en reserva y vuelve a levantar el bot cuando cierres el tuyo.

#### Publicar en otra carpeta

Con `-OutputPath` publicas en otra carpeta, pero el supervisor tiene que lanzar el bot desde esa misma carpeta para
aplicar la versión nueva: instala la tarea con `-PublishedAppPath` apuntando a ella (o con `-ExePath` y el
`IAConector.Api.exe` de esa carpeta; el supervisor aplica la versión que espere en `<carpeta>.next` también en ese
caso):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-autostart.ps1 -PublishedAppPath D:\IAConector\app
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -OutputPath D:\IAConector\app -Restart
```

Si publicas en una carpeta distinta de la por defecto, el script te lo recuerda.

### Desinstalar

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\uninstall-autostart.ps1
```

Borra la tarea y baja el supervisor y el bot que levantó. Con `-KeepRunning` solo borra la tarea: lo que esté
corriendo sigue, pero ya nadie lo vuelve a levantar si se cae.

### Correr desde el IDE con la tarea activa

Si la tarea tiene un bot corriendo, el que lances desde Visual Studio o `dotnet run` sale con código 3. Detén el
de la tarea (arriba) antes de depurar. `Bot:SingleInstance: false` apaga el candado, pero dos procesos con el
mismo token de Telegram se pisan (409); úsalo solo con otro bot o sin Telegram. Para dos bots distintos en el
mismo PC, dale a cada uno su propio `Bot:InstanceLockPath` (una ruta relativa se toma desde
`%LOCALAPPDATA%\IAConector`, no desde la carpeta desde la que se lanza el bot).

## 8. Probarlo

1. En el chat privado con el bot: `/start` y luego `/quiensoy`; debe mostrarte como `owner`.
2. `/ayuda` lista los comandos.
3. Escribe una pregunta normal: responde Claude.
4. Con herdr activo: `/sesiones`. En modo Forum, a los pocos segundos aparece un tema por sesión, con el estado del agente como ícono.
5. Con `Herdr:AllowCreateSessions: true`: `/nuevo <carpeta>` en General abre una sesión nueva y responde con el enlace a su tema.
6. Con `Herdr:Controller:Enabled: true`: más o menos un minuto después de arrancar el bot (la segunda revisión que no la encuentra) aparece la pestaña `controlador` con Claude Code y su tema. Ciérrala en herdr y en uno o dos minutos vuelve a aparecer.

## 9. Dar acceso a otras personas

- Quien le escribe al bot sin acceso, en privado o en un grupo permitido, queda **pendiente** (se le avisa una vez al
  día si `ChatAccess:NotifyPending` es `true`).
- A tu chat privado con el bot llega un aviso con su nombre, @usuario, id y canal, y tres botones: **Lector**,
  **Operador** o **Bloquear**. A quien bloqueas, el bot lo ignora sin avisarle. Si apruebas a alguien de Telegram, el
  bot le avisa que ya tiene acceso.
- `/acceso` lista a todas las personas con su rol y estado, con botones para cambiarlo; `/acceso pendientes`, solo las
  solicitudes. Funciona solo para owners y solo en el chat privado con el bot.
- Las solicitudes que nadie aprueba se borran a los 30 días (salvo con `Retention:Days: 0`, que apaga toda la
  limpieza), y no se aceptan más de 20 a la vez. Con
  `ChatAccess:AutoRegisterUnknown: false` a los desconocidos se los ignora en silencio.
- Para darle a alguien acceso de owner, agrégalo a `ChatAccess:Owners`. En el grupo Forum, además, suma su id a
  `Telegram:ForumAllowedUserIds`.
- Grupos normales (no Forum): agrégalos a `ChatAccess:Conversations` con su chat_id.

## 10. Problemas comunes

| Síntoma | Causa probable |
|---------|----------------|
| `409 Conflict` en el log | Hay otra instancia (por ejemplo, en Docker o en otro PC) o un webhook activo; deja una sola |
| La API sale enseguida con código 3 | Ya hay otra instancia en este PC con el candado; el log dice su PID |
| El bot se cae y no vuelve | La tarea `IAConector` no está instalada o está desactivada; revisa el log del supervisor |
| `ALERTA: el bot no compila` en el log | El supervisor corre `dotnet run` y el código no compila: corrígelo, o publica una versión que compile con `scripts\publish.ps1` |
| `ALERTA: el bot se cayó 3 veces en 2 min` | El bot falla al arrancar (por ejemplo, configuración inválida); la causa está en las líneas anteriores del log |
| `quedo en reserva` en el log | Otra instancia tiene el candado; el supervisor arranca el bot cuando esa se cierre |
| `/sesiones` dice «herdr no está corriendo» | Abre herdr; el bot lo vuelve a ver solo en la siguiente revisión |
| El bot no responde y no hay error | Tu id no está en `Owners` y quedaste pendiente |
| No se crean temas | Falta el permiso «Gestionar temas» o el `ForumChatId` no empieza con `-100` |
| «El conector X no autenticó» | Token vencido o ausente: `/mcp connect <nombre>` |
| Error al arrancar por la base | La carpeta de `Database:Path` no existe o no tiene permiso de escritura; el log dice qué archivo intentó abrir |
| `database is locked` en el log | Otro programa tiene la base abierta con un candado (por ejemplo, un visor de SQLite con un cambio sin guardar); ciérralo |
| `/sesiones` falla | herdr no está instalado o no está en el PATH (`Herdr:ExecutablePath`; `iaconector setup` guarda su ruta completa) |
| El log dice «Telegram está apagado y no hay configuración de usuario» | Falta correr `iaconector setup` (o configurar `Telegram` en appsettings) |
| `iaconector setup`: «otro programa está leyendo los mensajes de este bot» | IAConector ya está corriendo, en este u otro PC, o el bot tiene un webhook: detenlo y reintenta |
| macOS no deja abrir `IAConector.Api` | Vuelve a correr `install.sh` (le quita la cuarentena y lo firma) o autorízalo en Ajustes > Privacidad y seguridad |
| `iaconector: command not found` | `~/.local/bin` no está en tu PATH (macOS y Linux) o abriste la terminal antes de instalar (Windows) |
