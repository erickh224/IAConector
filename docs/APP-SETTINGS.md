# Configuración (appsettings)

El repo versiona el **catastro** de claves (`appsettings.template.json`); los archivos con valores reales son
locales y están en `.gitignore`. Para el paso a paso de la primera vez, ver [INSTALACION.md](INSTALACION.md).

## Archivos

| Archivo | Propósito | ¿En git? |
|---------|-----------|----------|
| `appsettings.template.json` | Todas las claves, sin credenciales | **Sí** |
| `appsettings.json` | Base local | No |
| `appsettings.Development.json` | Lo que usas al correr en tu PC | No |
| `appsettings.Production.json` | Solo si despliegas con `ASPNETCORE_ENVIRONMENT=Production` | No |
| `.env` / `.env.Development` | Variables para docker compose | No |
| `config.json` de usuario | Lo que escribe `iaconector setup`: token del bot, grupo, owner, carpeta y ejecutables de herdr y claude. Vive en `%APPDATA%\IAConector` (Windows), `~/Library/Application Support/IAConector` (macOS) o `~/.config/IAConector` (Linux); `IACONECTOR_CONFIG` apunta a otro archivo. En macOS y Linux, con permisos `600` | No |

Orden de lectura (el último gana): `appsettings.json`, `config.json` de usuario, `appsettings.<Entorno>.json`,
variables de entorno y línea de comandos. El paquete de instalación trae como `appsettings.json` la plantilla, así que
lo que configura el setup pisa sus valores por defecto. Si la carpeta del ejecutable tiene `appsettings.json` (el
programa instalado, la publicación del supervisor), los lee de ahí aunque lo lances desde otra carpeta (el comando
`iaconector`, launchd, systemd); con `dotnet run` desde la carpeta del proyecto, de la del proyecto.

Cualquier clave también se puede pasar como variable de entorno con `__` (por ejemplo
`Telegram__BotToken`, `Database__Path`).

Al agregar una clave nueva al código, agrégala también al template con un valor vacío o de ejemplo.

## Secciones

| Sección | Para qué | Claves que importan |
|---------|----------|---------------------|
| `Database` | Base SQLite (un archivo, sin servidor) | `Path` (vacío: `iaconector.db` en la carpeta de datos del usuario: `%LOCALAPPDATA%\IAConector` en Windows, `~/Library/Application Support/IAConector` en macOS, `~/.local/share/IAConector` en Linux; una ruta relativa se toma desde esa carpeta; la carpeta se crea si falta). `ConnectionStrings:DefaultConnection` ya no se usa: si sigue en tu appsettings, el log lo avisa y puedes borrarla |
| `Retention` | Limpieza del historial | `Days` (7 por defecto; `0` la apaga). Cada hora borra lo anterior a esa cantidad de días: historial de chat (`chat_interactions`), sesiones del asistente cerradas con sus mensajes, trabajos terminados o fallidos de la cola, auditoría de tools, `data_log` y delegaciones de herdr ya terminadas. Nunca borra usuarios, personas, identidades, grupos, temas de sesiones, delegaciones en curso, marcas de transcript, conectores MCP ni el estado del modo agente |
| `Anthropic` | Chat con Claude | `ApiKey` (obligatoria), `Model`, `TimeoutSeconds` |
| `ChatAssistant` | Comportamiento del chat | `TriggerKeywords` en grupos, `HistoryMaxMessages`, `SessionIdleTimeoutMinutes`, límites de adjuntos y respuesta, `Effort` |
| `ChatAccess` | Quién puede usar el bot | `Owners`, `Conversations`, `DefaultRole`, `MinimumRole`, `AutoRegisterUnknown`, `NotifyPending` |
| `Telegram` | Canal Telegram | `Enabled`, `BotToken`, `BotUsername`, `UsePolling`, `WebhookSecretToken` (obligatorio con `Enabled: true` y `UsePolling: false`: sin él el bot no arranca y el log dice por qué; con polling no se usa. Se pasa como `secret_token` en setWebhook y el webhook rechaza todo update que no lo traiga. El webhook atiende mensajes y botones igual que el polling; un cuerpo que no es JSON se responde con 400), `Mode`, `ForumChatId`, `ForumAllowedUserIds`, `WorkspaceNames`, `ForumOnSessionClosed`, `SessionMissingSecondsBeforeClose` (cuánto debe faltar una sesión antes de cerrar su tema, 60 por defecto), `SessionMissingCyclesBeforeClose` (además, revisiones seguidas; mínimo 2), `TopicStatusIcons` (ícono del tema según el estado del agente: `Enabled`, `Working`, `Blocked`, `Done`, `Idle`; cada valor es un emoji que Telegram admite para temas o su `custom_emoji_id`; vacío: ese estado no cambia el ícono y queda el último puesto; con `Enabled: false` los temas conservan el que tenían; el tema de una sesión que desaparece, o que ya no estaba al reiniciar el bot, vuelve a `Idle`), `GroupMessagesPerMinute`, `UpdateOffsetPath` (dónde se guarda el offset del polling para no repetir mensajes tras un reinicio; vacío: `telegram-offset` en la carpeta local de IAConector (`%LOCALAPPDATA%\IAConector` en Windows, `~/Library/Application Support/IAConector` en macOS, `~/.local/share/IAConector` en Linux); una ruta relativa se toma desde esa carpeta; un offset de más de 24 h se descarta y se vuelve a pedir desde 0, porque Telegram ya borró lo no confirmado y tras una semana sin updates reinicia los ids) |
| `WhatsApp` | Canal WhatsApp Cloud API | `Enabled`, `AccessToken`, `PhoneNumberId`, `AppSecret`, `VerifyToken` |
| `GoogleChat` | Canal Google Chat | `Enabled`, `UseSynchronousReplies`, cuenta de servicio |
| `OpenAiSpeech` | Transcribir notas de voz | `ApiKey`, `Model` |
| `Mcp` | Conectores MCP | `Servers` (remotos: `Name`, `Url`, `Enabled`, `AuthorizationToken`), `Local` (stdio: `Name`, `Command`, `Args`, `Enabled`), `PublicBaseUrl` para OAuth |
| `ToolPolicy` | Aprobación de tools | `Default` y `Rules` (`Match` con `*`, `Action`: `allow` / `ask` / `deny`) |
| `LocalKnowledge` | Carpeta de documentos | `Enabled`, `RootPath`, límites de lectura y envío, playbook |
| `Pdf` | Botón «📄 PDF» bajo los turnos de una sesión | `BrowserPath` (vacío: busca Microsoft Edge y después Google Chrome en sus carpetas de instalación de Windows, macOS o Linux y en el PATH; si lo indicas, tiene que ser la ruta completa al ejecutable y debe existir), `TimeoutSeconds` (espera máxima del navegador, 45 por defecto, entre 5 y 300; al vencer se cierra el navegador con sus procesos hijos), `MaxMarkdownChars` (largo máximo de la respuesta que se pasa a PDF; lo que sobra se recorta con aviso; 200000 por defecto), `MaxPdfBytes` (tamaño máximo del PDF que se manda, 20 MB por defecto). El PDF se arma en este equipo: el HTML sale de la respuesta con todo el texto escapado, sin imágenes ni enlaces que no sean `http`, `https` o `mailto`, con una política de contenido que no deja correr scripts ni cargar nada de afuera (los diagramas mermaid se muestran como código), en una carpeta temporal propia con un perfil de navegador vacío que se borra al terminar. Uno a la vez: si aprietas otro mientras se arma, te pide que lo vuelvas a apretar cuando llegue. Sin navegador, el botón lo explica |
| `AgentMode` | Modo agente | `DefaultWorkingDirectory`, `PermissionMode`, `TimeoutSeconds` |
| `ClaudeCode` | Ejecutable de Claude Code | `ExecutablePath` (nombre en el PATH o ruta completa; `iaconector setup` guarda la ruta completa, porque el arranque automático no siempre ve el PATH de tu terminal), `PermissionMode`, `DefaultTimeoutSeconds` |
| `Workspaces` | Repos conocidos por el modo agente | `Repositories` |
| `Herdr` | Integración con herdr | `Enabled`, `ExecutablePath` (como el de `ClaudeCode`), `TimeoutSeconds` (espera máxima por comando de herdr, 15 por defecto), `ListCacheMilliseconds` (cuánto se comparte el listado de agentes, pestañas y workspaces entre quienes lo piden; 1500 por defecto, 0 lo apaga; cualquier escritura lo invalida), `AllowedRootPath`, `WritableMode` (qué sesiones puede escribir el bot: delegar, responder, cerrar, cambiar modo. `Names` por defecto: solo las de `WritableSessionNames`, por nombre de pestaña o de agente, y con la lista vacía ninguna; `All`: toda sesión con Claude Code. Las que abre el bot y la sesión controlador son writable en ambos modos), `WritableSessionNames`, `AllowCreateSessions` (permite abrir sesiones nuevas: `/nuevo <carpeta> [nombre]` desde General, solo owner, y la tool de crear sesión; la carpeta debe quedar dentro de `AllowedRootPath` ya resueltos los enlaces y `..`, y solo ahí `/nuevo` acepta sola la pregunta de Claude Code «¿confías en esta carpeta?» (con la tool llega al chat con botones); `false` por defecto), `CreateSessionsWorkspaceId` (workspace de herdr donde `/nuevo` y la tool de crear sesión abren la pestaña; vacío: el de la sesión enfocada o la de actividad más reciente, y sin sesiones el que elija herdr), `ActivityPollSeconds` (cada cuánto se revisa herdr para avisos, temas e íconos; 5 por defecto y mínimo), `DirectTopicMessages` (texto del tema de una sesión directo al agente, por defecto `true`), `MirrorTerminalTurns` (los turnos que no pidió el chat, escritos en la terminal o empezados por el agente, llegan al tema de la sesión leídos del transcript, enteros y con su pie; por defecto `true`; con `false` el aviso de fin sale de la pantalla, recortado), `ProgressAfterSeconds` (segundos trabajando antes de dejar en el tema de la sesión un solo mensaje de avance con tiempo, pasos y último paso, que se edita cada minuto (una sola vez mientras espera un permiso) y queda con el resumen al terminar; usa solo los cupos que sobran del límite de envíos de Telegram; 90 por defecto, 0 lo apaga para todos; `/monitor avance off` lo apaga en un tema hasta reiniciar; mientras trabaja, el tema además muestra «escribiendo…»), `ClaudeProjectsPath` (transcripts de Claude Code; vacío: `~/.claude/projects`; si la carpeta no se puede recorrer, la respuesta sale de la pantalla y el log lo avisa una vez), `AskStepMilliseconds` (pausa tras cada tecla al responder una pregunta del agente desde el chat, antes de releer la pantalla; 300 por defecto), `DelegationReplyChars` (tope de la respuesta de una delegación cuando se lee de la pantalla, o del transcript en canales que mandan un solo mensaje como WhatsApp y Google Chat; en Telegram la del transcript va completa, partida en mensajes), `Controller` (sesión controlador: una pestaña con Claude Code que el bot mantiene abierta para hablarle desde su tema sin comandos. `Enabled` (`false` por defecto; necesita `Herdr:Enabled` y no depende de `AllowCreateSessions`), `Name` (nombre de la pestaña y del agente, `controlador` por defecto; se reconoce por él sin distinguir mayúsculas y, desde que el bot la ve, por su terminal), `Folder` (dónde arranca Claude, completa o relativa a `AllowedRootPath`; vacío: la raíz; si queda fuera de la raíz ya resueltos los enlaces y `..`, o no existe, el log lo dice una vez, no se abre nada y ninguna pestaña con ese nombre pasa a ser writable), `WorkspaceId` (vacío: como `/nuevo`, el de la sesión enfocada o la más reciente), `CheckIntervalSeconds` (cada cuánto se revisa, 60 por defecto y mínimo 15). Si falta dos revisiones seguidas, abre la pestaña y acepta solo el aviso de confianza de Claude Code; si Claude no arranca, cierra esa pestaña y reintenta esperando el doble cada vez, hasta 30 min, con un aviso en el log por racha y otro al recuperarse. Una pestaña con ese nombre pero sin Claude no se duplica ni se toca. Es writable aun con `WritableMode: Names` y tiene su tema como cualquier sesión) |
| `AgentJobProcessor` | Cola de turnos | `MaxConcurrency`, `PollingIntervalSeconds`, `LeaseDurationMinutes` (se renueva cada tercio mientras el turno corre, así que un turno largo no se repite; solo fija cuánto tarda en volver a la cola el job de un worker caído) |
| `Bot` | Instancia única | `SingleInstance` (por defecto `true`: si otra instancia tiene el candado, la API sale con código 3 sin arrancar; `false` lo apaga), `InstanceLockPath` (vacío: `iaconector.lock` en la carpeta local de IAConector (`%LOCALAPPDATA%\IAConector` en Windows, `~/Library/Application Support/IAConector` en macOS, `~/.local/share/IAConector` en Linux); una ruta relativa se toma desde esa carpeta, no desde el directorio actual). Ver [INSTALACION.md](INSTALACION.md), arranque automático |
| `Cors` | Orígenes de navegador que pueden llamar a la API | `AllowedOrigins` (orígenes exactos, por ejemplo `https://panel.midominio.cl`), `AllowLoopbackOrigins` (por defecto `true`: se aceptan localhost, 127.0.0.1 y ::1 en cualquier puerto; cualquier otro origen se rechaza) |
| `RegionalSettings` | Zona horaria | `TimeZoneId` (default `America/Santiago`) |
| `ApiKeys` | Llaves de la API HTTP | Arreglo de claves; vacío (como viene en la plantilla) deja cerradas las rutas que la piden |
| `ElasticApm` | Trazas (opcional) | `Enabled`, `ServiceName` |

El detalle de cada clave está en las clases `*Options` del código (cada una documenta sus propiedades).

## API Key

`ApiKeyMiddleware` está **activo**: las llamadas HTTP necesitan el header con una de las claves de `ApiKeys`.

```http
POST /api/v1/claude/test HTTP/1.1
X-API-KEY-IAConector: tu-clave
```

- Varias claves: un elemento por clave en el arreglo, o varias separadas por `;`.
- Quedan fuera los webhooks de los canales y `/api/v1/mcp/oauth-callback`.
- `/swagger` se abre sin llave solo en desarrollo.
- Para cambiar las rutas excluidas: `BuildExcludedRoutes` en `IAConector.Api/Filters/ApiKeyMiddleware.cs`.

Con Telegram en modo polling no necesitas exponer la API: el bot sale a buscar los mensajes.
