# Instalación y configuración

Guía para dejar IAConector funcionando en un PC con Windows: base de datos, bot de Telegram, grupo con temas,
permisos y appsettings. Ningún paso necesita subir credenciales al repo.

## 1. Requisitos

| Herramienta | Para qué | ¿Obligatoria? |
|-------------|----------|---------------|
| .NET 10 SDK | Compilar y correr la API | Sí |
| PostgreSQL 16 (Docker sirve) | Historial, accesos, cola de trabajos | Sí |
| Cuenta de Telegram | Crear el bot y usarlo | Sí, si usas Telegram |
| Llave de la API de Anthropic | Chat normal con Claude | Sí |
| Claude Code CLI con sesión iniciada | Modo agente (`/agente on`) | Opcional |
| herdr | Ver y manejar sesiones de agentes | Opcional |
| Node.js (`npx`) | Servidores MCP locales como filesystem | Opcional |
| Llave de OpenAI | Transcribir notas de voz | Opcional |

## 2. Base de datos

Con Docker:

```powershell
docker run -d --name iaconector-pg --restart unless-stopped `
  -e POSTGRES_USER=iaconector -e POSTGRES_PASSWORD=<elige-una-clave> -e POSTGRES_DB=iaconector `
  -p 5432:5432 postgres:16-alpine
```

La API crea las tablas sola al arrancar (migraciones automáticas); solo hace falta que la base exista.

## 3. Crear el bot de Telegram

1. En Telegram abre **@BotFather** y envía `/newbot`.
2. Elige un nombre visible y un usuario que termine en `bot` (por ejemplo `MiConectorBot`).
3. BotFather te entrega el **token** (`123456789:AA...`). Guárdalo: va en `Telegram:BotToken` y no se comparte.
4. Opcional, en BotFather:
   - `/setjoingroups` → **Enable**, si vas a usar el modo Forum.
   - `/setcommands` para que Telegram sugiera los comandos (`ayuda`, `nuevo`, `estado`, `quiensoy`, `mcp`,
     `agente`, `sesiones`, `leer`, `modo`).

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
| `ConnectionStrings:DefaultConnection` | `Host=localhost;Port=5432;Database=iaconector;Username=iaconector;Password=<tu-clave>` |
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
| `Herdr` | `Enabled: true` para `/sesiones`, `/leer`, `/modo`, delegar tareas y avisos de actividad. `AllowedRootPath` limita las carpetas |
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
- El supervisor corre `dotnet run --project IAConector.Api --launch-profile http`. Con `-ExePath` corre un
  ejecutable publicado (`dotnet publish`) en vez de compilar cada vez; con `-NoStart` registra la tarea sin
  arrancarla.
- Si el bot termina, lo relanza: espera 5 s, y el doble cada vez que vuelve a caerse, hasta 5 min. Si alcanzó a
  estar arriba 10 min, la espera vuelve a 5 s.
- Si el bot sale con **código 3** (otra instancia tiene el candado), el supervisor no insiste y termina. La tarea
  lo vuelve a intentar en el próximo disparo, así que si el otro bot se cae, el de la tarea toma su lugar en
  15 min como máximo.

Antes de instalarla, detén el bot que hayas levantado a mano; si no, ese sigue y el de la tarea sale con código 3.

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

### Reiniciar tras un cambio de código

Con la tarea activa, baja **solo** el bot y deja que el supervisor lo vuelva a compilar y lanzar:

```powershell
Stop-Process -Name IAConector.Api
```

El supervisor corre otra vez `dotnet run`, que compila los cambios. Lo relanza en 5 s si el bot llevaba 10 min o
más arriba; si se reinició hace poco, la espera es mayor (hasta 5 min). Sigue el log para ver cuándo arranca.

No corras `dotnet run` a mano mientras la tarea esté activa: compite con el supervisor. Si el supervisor gana, el
tuyo sale con código 3 o falla al compilar porque `IAConector.Api.exe` está en uso; si ganas tú, el supervisor
sale con código 3 y tu bot queda corriendo sin nadie que lo vuelva a levantar.

Con `-ExePath` el supervisor no compila: desactiva la tarea y baja el supervisor (arriba), publica de nuevo en esa
carpeta y vuelve a activar y arrancar la tarea.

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

## 9. Dar acceso a otras personas

- Quien le escribe al bot sin acceso queda **pendiente** (se le avisa si `ChatAccess:NotifyPending` es `true`).
- Al arrancar, el log lista los pendientes con su canal e id.
- Para autorizarlo: agrégalo a `ChatAccess:Owners`, asígnale un rol en la tabla `api.chat_principals` o, en el
  grupo Forum, suma su id a `Telegram:ForumAllowedUserIds`.
- Grupos normales (no Forum): agrégalos a `ChatAccess:Conversations` con su chat_id.

## 10. Problemas comunes

| Síntoma | Causa probable |
|---------|----------------|
| `409 Conflict` en el log | Hay otra instancia (por ejemplo, en Docker o en otro PC) o un webhook activo; deja una sola |
| La API sale enseguida con código 3 | Ya hay otra instancia en este PC con el candado; el log dice su PID |
| El bot se cae y no vuelve | La tarea `IAConector` no está instalada o está desactivada; revisa el log del supervisor |
| El bot no responde y no hay error | Tu id no está en `Owners` y quedaste pendiente |
| No se crean temas | Falta el permiso «Gestionar temas» o el `ForumChatId` no empieza con `-100` |
| «El conector X no autenticó» | Token vencido o ausente: `/mcp connect <nombre>` |
| Error al arrancar por la base | Postgres apagado o `DefaultConnection` incorrecta |
| `/sesiones` falla | herdr no está instalado o no está en el PATH (`Herdr:ExecutablePath`) |
