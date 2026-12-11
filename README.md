# IAConector

Puente entre tus chats (Telegram, WhatsApp, Google Chat) y Claude. Corre en tu propio PC: le escribes al bot desde
el teléfono y él conversa con Claude, usa tus conectores MCP, lee documentos locales y, si lo activas, maneja
agentes de Claude Code que corren en tu máquina a través de herdr.

> Instalación y configuración paso a paso: **[docs/INSTALACION.md](docs/INSTALACION.md)**.

## Qué puede hacer

| Área | Qué hace |
|------|----------|
| Chat con Claude | Conversa con historial por chat; `/nuevo` empieza de cero y `/estado` muestra tokens y modelo |
| Adjuntos | Fotos, PDF y documentos de texto van a Claude; las notas de voz se transcriben (OpenAI) |
| Canales | Telegram (privado y grupo con temas), WhatsApp Cloud API y Google Chat |
| Control de acceso | Owners por configuración, roles (`reader`, `operator`, `owner`), desconocidos quedan pendientes |
| Conectores MCP | Remotos (por ejemplo Linear) con token o OAuth vía `/mcp connect`; locales por stdio (por ejemplo filesystem) |
| Documentos locales | Lista, busca, lee y envía archivos de una carpeta permitida |
| Modo agente | `/agente on`: cada mensaje lo procesa Claude Code local, con acceso amplio a la máquina |
| herdr | Lista sesiones, lee su pantalla, delega tareas a una pestaña, cambia el modo de permisos y avisa cuando un agente termina o pide permiso |
| Modo Forum (Telegram) | Un supergrupo con temas: General es la vista global y cada sesión de herdr tiene su tema, que se crea, renombra, cierra y reabre solo. En el tema llegan con botones los permisos que pida la sesión (si escribes mientras espera uno, vuelve el diálogo) y sus preguntas (AskUserQuestion: una opción por botón; en las de varias opciones, casillas ☑/☐ y «Enviar», o «Siguiente» si vienen más preguntas; «Otro…» te pide el texto y tu siguiente mensaje en esa conversación, antes de 5 min, se escribe como respuesta (si la pregunta ya se respondió por otro lado, tu mensaje sigue su camino normal; si el campo ya tiene texto escrito en la terminal, no se escribe encima); con varias preguntas llegan una tras otra y al final «Enviar respuestas»; la pregunta de una tarea pedida desde General o el privado también llega al tema, con los mismos botones), los turnos escritos en la terminal (completos, desde el transcript), «escribiendo…» y un avance en los turnos largos |
| Sesión controlador | Con `Herdr:Controller:Enabled`, siempre hay una pestaña de herdr con Claude Code (`controlador` por defecto) para pedirle desde su tema lo que no tiene comando. Si falta dos revisiones seguidas (al prender el PC o si la cerraste), el bot la vuelve a abrir en su carpeta, dentro de `Herdr:AllowedRootPath`, y acepta solo el aviso de confianza de Claude Code. Siempre es writable y tiene su tema como cualquier sesión. Si queda una pestaña con ese nombre pero sin Claude, no abre otra: arranca Claude en ella o ciérrala |
| Archivos al agente | En el tema de una sesión, una foto, documento, audio o video (hasta 20 MB, el tope de Telegram) se guarda en `.iaconector/inbox` de la carpeta de la sesión y el agente recibe su ruta junto con la leyenda. Un álbum llega en un solo mensaje, antes que el texto que escribas después. El bot no toca ningún `.gitignore`: si no quieres que `.iaconector` termine en un commit, ignóralo tú. Si la carpeta de la sesión está fuera de `Herdr:AllowedRootPath`, se guarda en `%LOCALAPPDATA%\IAConector\inbox\<terminal>` |
| Archivos del agente | Si la respuesta final de un agente (de una tarea pedida desde el chat o de un turno escrito en la terminal que se reenvía a su tema) menciona imágenes (png, jpg, gif, webp) o PDF locales, por ruta absoluta o relativa a su carpeta, llegan después del texto y sin sonido: hasta 5, de hasta 10 MB cada una. Solo salen archivos dentro de `Herdr:AllowedRootPath` o de la carpeta de la sesión, ya resueltos los `..` y los enlaces, y cuyo contenido es de verdad una imagen o un PDF |
| Política de tools | Cada tool se permite, se pregunta (botones de aprobación) o se niega según reglas |
| Auditoría | Interacciones, tokens y uso de tools quedan en un archivo SQLite local; pasados `Retention:Days` (7 por defecto) se borran solos |
| Trabajos durables | Los turnos largos van a una cola en base de datos con concurrencia; si el proceso se cae, se retoman al volver |

Comandos del chat: `/ayuda` lista todos y el bot publica su menú «/» en Telegram al arrancar. En General los comandos
de una sesión llevan su número (`/pantalla 3`); en el tema de la sesión van sin número.

| Comando | Qué hace |
|---------|----------|
| `/nuevo` | Sin nada, conversación nueva con el asistente. `/nuevo <carpeta o repo> [nombre]` abre una sesión de Claude Code en esa carpeta (dentro de `Herdr:AllowedRootPath`) y le crea su tema; solo owner y con `Herdr:AllowCreateSessions`. En un tema, igual que `/limpiar` |
| `/agentes`, `/sesiones` | Las sesiones con su estado; `/agentes` pone primero las que esperan permiso y trae un botón a cada tema |
| `/pantalla`, `/leer` | La pantalla actual de la sesión; `/monitor 10-200` fija cuántas líneas leen en ese tema `/pantalla`, `/leer`, el botón «👀 Ver» y la respuesta final o el aviso de fin cuando salen de la pantalla (sin transcript). Se pierde al reiniciar |
| `/si`, `/no` | Responde el permiso que está en pantalla (relee la pantalla antes; si la sesión no espera nada o te está haciendo una pregunta, no hace nada). `/si` elige el sí que no amplía permisos (nunca «don't ask again», «auto-accept» ni «bypass»); si solo hay de esos, no responde y te muestra las opciones para `/k` |
| `/parar` | Manda Esc: corta lo que esté haciendo el agente |
| `/k <teclas>` | Teclas sueltas: `enter`, `esc`, `tab`, `shift+tab`, flechas, `ctrl+c`, `space`, `1` a `9` |
| `/ultimo` | Vuelve a mandar la última respuesta completa del agente |
| `/skills [filtro]` | Las skills de Claude Code de la sesión, con un botón que le manda `/<skill>` (hasta 20; filtra para ver otras) |
| `/limpiar`, `/resumir` | Mandan `/clear` (con confirmación) y `/compact` al agente |
| `/modo [auto\|manual]` | Ve o cambia el modo de permisos de la sesión |
| `/estado`, `/quiensoy`, `/mcp`, `/agente` | Del asistente: tokens de la conversación, tu rol, conectores MCP y modo agente |

En el tema de una sesión, lo demás va al agente: un `/comando` que no es del bot (`/compact`, `/help`, una skill) va tal
cual, y con `//` va al agente aunque el bot tenga uno igual (`//estado` llega como `/estado`). El mensaje entregado se
marca con 👀; si respondes o citas otro mensaje, el agente recibe esa cita como contexto, y su respuesta final llega
como respuesta a tu mensaje.

## Qué no hace (límites conocidos)

- **No es un servicio en la nube.** Vive en tu PC: si el PC se apaga, el bot no responde. Si el proceso se cae,
  la tarea de arranque automático lo vuelve a levantar ([INSTALACION.md](docs/INSTALACION.md), sección 7).
- **Una sola instancia.** Con polling de Telegram, dos procesos a la vez chocan (error 409). En un mismo PC lo
  impide un candado: la segunda sale con código 3. Entre PCs distintos o con un contenedor, el candado no alcanza.
- **El modo agente y herdr requieren la máquina local** con Claude Code y herdr instalados; no funcionan en un contenedor.
- **No es una base de conocimiento con búsqueda semántica.** Los documentos locales se buscan por texto; no hay
  embeddings ni citas a fuentes indexadas.
- **No expone su propio servidor MCP**: consume conectores, no los publica.
- **Los conectores MCP remotos sin credenciales no se usan.** Si uno falla al autenticar, queda marcado
  «hay que reconectarlo» hasta que lo conectes de nuevo.
- **WhatsApp y Google Chat son MVP**: funcionan, pero el canal más probado es Telegram. El modo Forum es solo de Telegram.
- **Borrar un tema en Telegram no toca herdr.** La sesión sigue viva; el bot recrea el tema una vez y, si lo
  vuelves a borrar, lo deja en silencio.
- **Límites de Telegram**: los mensajes largos se parten (4096 caracteres) y solo el primero suena; en grupos se respetan
  ~20 mensajes por minuto. El bot solo puede bajar archivos de hasta 20 MB.

## Stack

| Capa | Tecnología |
|------|------------|
| Runtime | .NET 10, ASP.NET Core (minimal APIs + hosted services) |
| Persistencia | SQLite en un solo archivo (sin servidor ni Docker), EF Core (snake_case), Ardalis.Specification; migraciones automáticas al arrancar |
| IA | Anthropic Messages API (chat), Claude Code CLI (modo agente), OpenAI speech-to-text (voz) |
| Integraciones | Telegram Bot API (long polling o webhook, temas de foro), WhatsApp Cloud API, Google Chat, MCP (HTTP + OAuth, stdio), herdr CLI |
| Pruebas | xUnit, FluentAssertions, Moq |
| Opcional | Contenedor solo para el chat (Docker), Elastic APM |

## Estructura

```
IAConector.sln
├── IAConector.Api                 → Composition root: endpoints, webhooks, hosted services (polling, cola, watchers)
├── IAConector.Application         → Casos de uso por módulo (ChatAssistant, Identity, Mcp, HerdrSessions, SessionTopics, ...)
├── IAConector.Domain              → Entidades
├── IAConector.Abstractions      → Contratos (ports) compartidos
├── IAConector.Infra.EntityFramework    → SQLite + EF Core + migraciones
├── IAConector.Infra.Anthropic          → Cliente de la API de Claude
├── IAConector.Infra.ClaudeCode         → Ejecuta Claude Code CLI en modo agente
├── IAConector.Infra.Mcp                → Servidores MCP locales (stdio)
├── IAConector.Infra.Herdr              → Cliente de la CLI de herdr
├── IAConector.Infra.Telegram / WhatsApp / GoogleChat → Adaptadores de canal
├── IAConector.Infra.OpenAi             → Transcripción de voz
├── IAConector.Infra.Documents          → Extracción de texto de adjuntos
└── IAConector.Tests               → Pruebas unitarias
```

La base salió de una plantilla en capas: `Application` no referencia `IAConector.Infra.*`, y `Api` es el único lugar que
arma las dependencias. Detalle en [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Inicio rápido

```powershell
cd IAConector.Api
Copy-Item appsettings.template.json appsettings.Development.json   # completar según docs/INSTALACION.md
cd ..
dotnet build IAConector.sln
dotnet test IAConector.sln
dotnet run --project IAConector.Api --launch-profile http          # http://localhost:5180
```

En el log debe aparecer `Telegram polling started.` No hay base que instalar: al arrancar, la API crea o actualiza
`iaconector.db` en la carpeta de datos del usuario (ver [INSTALACION.md](docs/INSTALACION.md), sección 2).

## Configuración y secretos

- `IAConector.Api/appsettings.template.json` es el catastro de **todas** las claves, sin credenciales. Es el único
  appsettings que va al repo.
- `appsettings.json`, `appsettings.Development.json`, `appsettings.Production.json`, `.env` y `.env.Development`
  están en `.gitignore`: se crean copiando el template y se quedan en tu máquina.
- Nunca subas tokens del bot ni llaves de Anthropic/OpenAI.

## Documentación

| Documento | Contenido |
|-----------|-----------|
| [docs/INSTALACION.md](docs/INSTALACION.md) | Bot de Telegram, grupo con temas, permisos, appsettings y primer arranque |
| [docs/PRODUCTO.md](docs/PRODUCTO.md) | Estado por área y lo que viene |
| [docs/APP-SETTINGS.md](docs/APP-SETTINGS.md) | Qué hace cada sección de configuración y la API Key |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Capas, flujo de un mensaje, módulos y persistencia |
| [docs/PREREQUISITES.md](docs/PREREQUISITES.md) | SDK y herramientas de desarrollo |
| [docs/UNIT-TESTING.md](docs/UNIT-TESTING.md) | Pruebas unitarias |
| [docs/CODE-STYLE.md](docs/CODE-STYLE.md) | Formato y convenciones |
| [docs/DOCKER.md](docs/DOCKER.md) | Correr solo el chat en un contenedor y qué funciona ahí |
| [docs/Todo](docs/Todo) | Planes, backlog y riesgos de seguridad |
