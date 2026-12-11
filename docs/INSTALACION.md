# Instalación y configuración

Guía para dejar IAConector funcionando en un PC con Windows: bot de Telegram, grupo con temas, permisos y
appsettings. La base de datos no se instala: es un archivo SQLite que la API crea sola. Ningún paso necesita subir credenciales al repo.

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

- Escríbele a **@userinfobot**, o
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
| `Mcp:Servers` | Conectores remotos. Sin `AuthorizationToken` se conectan por OAuth con `/mcp connect <nombre>`, que necesita `Mcp:PublicBaseUrl` alcanzable desde el navegador |
| `Mcp:Local` | Servidores locales por stdio: `Name`, `Command`, `Args`, `Enabled` |
| `LocalKnowledge` | `RootPath` con la carpeta de documentos que el bot puede leer y enviar |
| `ToolPolicy` | Reglas `allow` / `ask` / `deny` por nombre de tool (admite `*`) |
| `WhatsApp` / `GoogleChat` | Otros canales; necesitan URL pública para el webhook |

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

Corre **una sola instancia**: al arrancar, la API toma un candado (`%LOCALAPPDATA%\IAConector\iaconector.lock`).
Si ya hay otra corriendo, la nueva escribe `Ya hay otra instancia de IAConector corriendo (PID …)` y sale con
**código 3** sin arrancar nada. Para ver cuál es: `tasklist | findstr IAConector`. El candado lo suelta Windows
cuando el proceso termina, aunque muera de golpe, así que no hay que borrar nada a mano.

## 7. Arranque automático (Windows)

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

- Quien le escribe al bot sin acceso queda **pendiente** (se le avisa si `ChatAccess:NotifyPending` es `true`).
- Al arrancar, el log lista los pendientes con su canal e id.
- Para autorizarlo: agrégalo a `ChatAccess:Owners`, asígnale un rol en la tabla `chat_principals` o, en el
  grupo Forum, suma su id a `Telegram:ForumAllowedUserIds`.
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
| `/sesiones` falla | herdr no está instalado o no está en el PATH (`Herdr:ExecutablePath`) |
