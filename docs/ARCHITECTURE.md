# Arquitectura

IAConector es un Worker Service de .NET 10 que corre en el PC del usuario. Une Telegram con las sesiones de Claude
Code que corren en herdr: recibe los mensajes, decide si quien escribe tiene acceso, entrega a cada sesión lo que se
escribe en su tema y refleja en Telegram lo que pasa en herdr. No llama a ninguna API de IA de pago: el trabajo lo
hace Claude Code en tu PC.

## Un Worker Service, no una API web

Un **Worker Service** es un programa de .NET que corre en segundo plano sobre el *Generic Host*
(`Host.CreateApplicationBuilder`, la plantilla `dotnet new worker`). El host le da lo mismo que a una aplicación web
(configuración, inyección de dependencias, log, validación de opciones y un apagado ordenado con Ctrl+C o la señal
del sistema), pero no trae un servidor HTTP: el trabajo lo hacen los *hosted services*, clases que arrancan con el
proceso y corren hasta que se detiene.

El bot es exactamente eso. Casi todo lo que hace sale de él: pide los mensajes a Telegram por long polling, toma
mensajes de la cola, revisa herdr cada pocos segundos y limpia lo viejo cada hora. Nadie tiene que llamarlo, así
que no necesita un puerto abierto. Por eso `IAConector.Worker` es un Worker Service y no una API:

- **Sin HTTP fijo.** No hay Kestrel escuchando al arrancar. `OnDemandHttpServer` (en `IAConector.Worker/Http`) es un
  hosted service más que abre un Kestrel en `127.0.0.1` (o en `Http:BindAddress`, puerto `Http:Port`) solo si hace
  falta, es decir, si Telegram usa webhook en vez de polling (`Telegram:UsePolling: false`). Para eso el proyecto referencia
  el framework compartido `Microsoft.AspNetCore.App` (Kestrel y el ruteo de minimal APIs), sin MVC ni Swagger.
  `IAConector.Application` también lo referencia, porque ahí viven el plan y los errores del HTTP de entrada
  (`Services/Http/InboundHttpPlan.cs` e `InboundHttpErrors.cs`); por eso `IAConector.Desktop`, que referencia
  `Application`, lo arrastra igual.
- **Un solo ejecutable para el bot.** El mismo programa corre los subcomandos (`setup`, `notify`, `status`, `restart`,
  `stop`, `autostart`, `admin`, `vincular`, `--version`), que hacen su trabajo y salen sin levantar el host.
  `run --supervised` es el supervisor: tampoco levanta el host, lanza el bot como proceso hijo y lo vuelve a lanzar si
  termina (`BotSupervisor`, ver [INSTALACION.md](INSTALACION.md#el-supervisor-iaconector-run---supervised)).
- **La administración local no es HTTP.** `iaconector admin` y la [app de escritorio](DESKTOP.md) hablan con el bot por el
  [canal local](#canal-local-de-administración), una tubería con nombre o un socket Unix: tampoco abre un puerto.
- **El entorno** sale de `DOTNET_ENVIRONMENT` (también se acepta `ASPNETCORE_ENVIRONMENT`, por compatibilidad); el
  perfil `worker` de `launchSettings.json` lo deja en `Development`.

### Organización de `IAConector.Worker`

| Carpeta | Qué contiene |
|---------|--------------|
| `Program.cs` | Corto: un subcomando, o el host (log, configuración, candado de instancia única, servicios, migraciones y `RunAsync`) |
| `Commands` | Los subcomandos del ejecutable y la configuración que leen sin levantar el host |
| `Hosting` | Cómo se arma el host: log rotado, fuentes de configuración, candado, registro de servicios (también el del canal local) y preparación de la base |
| `Http` | El HTTP bajo demanda: `OnDemandHttpServer`, el pipeline (ruteo) y la ruta del webhook de Telegram. El plan de qué abrir y el manejo de errores están en `IAConector.Application/Services/Http` |
| `Services` | Los hosted services del chat, de herdr y del canal local (`Admin`), y el registro de los conectores de canal |

El ejecutable se llama `iaconector` (`AssemblyName`): es el mismo comando que se usa en la terminal. Al actualizar, el
instalador del paquete `.zip` (`scripts/install/install.ps1`) borra el `IAConector.Api.exe` y el acceso
`iaconector.cmd` de versiones anteriores; el instalador de Velopack no los toca.

## Capas

El proyecto partió de una plantilla en capas con contratos compartidos (ports) y adaptadores intercambiables:

```
Worker ──► Application ──► Domain
 │              └────────► IAConector.Abstractions (ports)
 ├──► IAConector.Infra.EntityFramework ──► IAConector.Abstractions + Domain
 └──► IAConector.Infra.Herdr, Telegram, LocalControl, Documents, Whisper ──► IAConector.Abstractions

Desktop ──► Application, Infra.LocalControl (cliente del canal), Infra.Telegram (solo la configuración guiada)
```

| Capa | Proyecto | Responsabilidad |
|------|----------|-----------------|
| Worker | `IAConector.Worker` | El ejecutable del bot: subcomandos, composition root (DI), hosted services y HTTP bajo demanda (webhook de Telegram) |
| Desktop | `IAConector.Desktop` | La app de escritorio (Avalonia, MVVM): otro cliente del bot, con su propia composition root; además actualiza la app y el bot con Velopack e instala herdr y Claude Code con tu permiso ([DESKTOP.md](DESKTOP.md)) |
| Application | `IAConector.Application` | Casos de uso por módulo (`Modules/<Módulo>`): Managers, AppServices, opciones |
| Domain | `IAConector.Domain` | Entidades persistidas |
| Abstractions | `IAConector.Abstractions` | Interfaces (ports) que Application usa y la infraestructura implementa |
| Infra | `IAConector.Infra.*` | Adaptadores: base de datos, Telegram, herdr, canal local, PDF y transcripción de notas de voz |

Reglas:

1. **Application no referencia `IAConector.Infra.*`**: solo conoce interfaces de `IAConector.Abstractions`.
2. **Worker y Desktop son los únicos lugares que arman dependencias**, cada uno las suyas: el bot en
   `Hosting/BotServiceRegistration.cs` (llama a cada `Add<Algo>()`) y la app en `Services/DesktopServices.cs`.
3. **Desktop es un cliente, no un segundo bot.** Solo referencia `Application` (y con ella `Domain` y `Abstractions`),
   `Infra.LocalControl` para el cliente del canal e `Infra.Telegram` para validar el token y detectar el grupo en la
   configuración guiada. Nunca referencia `Infra.EntityFramework` ni los demás adaptadores del bot: no abre la base ni
   arranca hosted services. Lee y cambia el estado del bot solo por el canal local; escribe `config.json` solo con
   `UserConfigSetup`, e inicia o detiene el bot solo con `BotServiceControl` y `ServiceControlPlanner`. Hace dos cosas
   más que la terminal no hace: actualiza con Velopack (`Services/Updates`; `UpdateCoordinator` detiene el bot con ese
   mismo plan antes de que Velopack reemplace los binarios y lo vuelve a arrancar al abrir la versión nueva) e instala
   herdr y Claude Code con los instaladores oficiales, solo si aceptas (`Services/ToolInstaller.cs`).
4. **Lo que comparten la terminal y la app vive en `Application`**, no en uno de los dos: `ClientConfiguration` y
   `BotLocations` (qué configuración leer y dónde están la base, el log, el candado y el canal), `BotServiceControl`
   (arranque automático y proceso del bot), `UserConfigSetupInput` (reglas de las respuestas de la configuración
   guiada) y `LocalAdminText` (los textos en español del estado y de los cambios de acceso). En `Infra.Telegram`,
   `TelegramSetupClient.CheckTokenAsync` y `TelegramChatSearch` validan el token y buscan el grupo para ambos.
5. Un adaptador nuevo es un proyecto `IAConector.Infra.<Tecnología>` que implementa un port y expone `Add<Tecnología>()`.

## Ports y adaptadores

| Port (IAConector.Abstractions) | Adaptador |
|----------------------------|-----------|
| `IUnitOfWork`, `IRepositoryAsync<T>`, stores de sesiones/temas/cola, retención | `IAConector.Infra.EntityFramework` (SQLite) |
| `IHerdrClient` | `IAConector.Infra.Herdr` (CLI de herdr) |
| `IChatOutboundClient`, `IChatFileSender`, `IChatProgressReporter`, `IChatTextRequest`, `IChatTopicGateway`, `IChatMediaDownloader`, `IChatReactions`, `IChatBotProfile` (nombre visible del bot), botones y «escribiendo…» | `IAConector.Infra.Telegram` |
| `ITelegramPairingApi` | `IAConector.Infra.Telegram` (`getChat` y `getChatMember` para vincular el grupo) |
| `ITelegramPairingInbox` (lo implementa `PairingCoordinator`, en `Application`; el sondeo y el webhook de Telegram lo llaman) | `IAConector.Infra.Telegram` |
| `IMarkdownPdfRenderer` | `IAConector.Infra.Documents` (el PDF con Edge o Chrome sin interfaz) |
| `IVoiceTranscriber` | `IAConector.Infra.Whisper` (OGG/Opus a PCM con Concentus y transcripción en la CPU con Whisper.net, que envuelve whisper.cpp; el modelo lo baja y verifica `WhisperModelStore`) |
| `ILocalControlHandler` y los contratos del protocolo (los implementa `Application`; el transporte los llama) | `IAConector.Infra.LocalControl` (tubería con nombre o socket Unix, y el cliente) |

## Flujo de un mensaje

```mermaid
sequenceDiagram
    participant TG as Telegram
    participant Bot as IAConector.Worker
    participant Cola as agent_jobs (SQLite)
    participant Proc as AgentJobProcessorService
    participant In as ChatInbound
    participant Herdr as Sesión de herdr (Claude Code)

    TG->>Bot: Polling o webhook
    Bot->>Cola: Encola el mensaje (sin duplicados)
    Proc->>Cola: Toma el siguiente (uno por conversación a la vez)
    Proc->>In: HandleInboundAsync
    In->>In: ¿Mencionan al bot? ¿Quién es y qué rol tiene?
    alt Comando (/ayuda, /agentes, /si, ...)
        In-->>TG: Respuesta directa
    else Mensaje en el tema de una sesión
        In->>Herdr: Escribe el texto (y la ruta de los adjuntos) en la pestaña
        In-->>TG: Reacción 👀 en tu mensaje
        Herdr-->>TG: La respuesta llega por HerdrActivityWatcherService
    else Chat privado del owner, con la sesión controlador activa
        In->>Herdr: Escribe el texto (o los adjuntos, o la nota de voz transcrita) en la pestaña controlador
        In-->>TG: Reacción 👀 en tu mensaje
        Herdr-->>TG: La respuesta vuelve al privado por HerdrDelegationWatcherService
    else Tema sin sesión
        In-->>TG: Ofrece abrir o vincular una sesión ahí
    else Fuera de las sesiones
        In-->>TG: Un aviso fijo: cómo llegar a una sesión
    end
```

- **La cola es durable**: si el proceso se cae a mitad de un mensaje, el trabajo sigue en `agent_jobs` y se retoma.
- **Concurrencia**: hasta `AgentJobProcessor:MaxConcurrency` mensajes en paralelo, nunca dos de la misma conversación.
- **Fuera de las sesiones el bot no conversa.** El chat privado y el tema General responden comandos; a lo demás, un
  aviso fijo (`OutsideSessionText`), que en los grupos sale como mucho una vez cada 6 horas por conversación. La
  excepción es el chat privado de un owner con la sesión controlador activa (`Herdr:Controller:AnswerPrivateChat`,
  `true` por defecto): lo que no es comando va a la pestaña controlador por el mismo camino que un mensaje en el tema de
  una sesión (`DelegateDirectAsync`, con el privado como quien pidió), así que la respuesta vuelve al privado. La
  delegación reclama ese tramo del transcript, por eso el espejo no lo repite en el tema de la sesión controlador; sus
  preguntas (AskUserQuestion) sí llegan también al tema, como las de una skill mandada desde General. Si la sesión
  controlador no está abierta, el bot avisa «⏳ Abriendo <nombre>…», la abre en ese momento con
  `IHerdrControllerKeeper.OpenNowAsync` (el mismo `HerdrControllerKeeper` de la revisión periódica, con un candado para
  que los dos no abran dos pestañas) y le entrega el mensaje; si no puede, responde por qué y que el mensaje no llegó.
  Lo mismo pasa con un mensaje en el tema de la sesión controlador cuando ese tema quedó cerrado o sin sesión. Si su configuración no sirve o herdr
  no responde, el aviso dice que no está disponible. En un grupo sin temas el bot
  solo atiende lo que lo menciona o es un comando.

## Procesos en segundo plano

| Hosted service | Qué hace |
|----------------|----------|
| `TelegramPollingHostedService` | Long polling de Telegram (sin URL pública) |
| `AgentJobProcessorService` | Procesa la cola de mensajes entrantes |
| `HerdrActivityWatcherService` | Cada ~5 s revisa herdr: sincroniza los temas del foro y pone el estado del agente como ícono de su tema; en el tema de cada sesión muestra con botones el permiso que pida (aunque nadie la haya delegado), reenvía desde el transcript los turnos escritos en la terminal, mantiene «escribiendo…» y un mensaje de avance en los turnos largos. Sin tema, avisa por privado cuando un agente termina o pide permiso |
| `HerdrDelegationWatcherService` | Sigue las tareas delegadas a una pestaña de herdr y devuelve el resultado al chat |
| `HerdrControllerWatcherService` | Mantiene abierta la sesión controlador de herdr, si está habilitada: la abre si falta y vuelve a arrancar Claude en su pestaña si quedó sin él. Con `Herdr:Controller:Name` vacío, la nombra como el bot (`IChatBotProfile`, `getMe` de Telegram) |
| `TelegramCommandMenuService` | Publica una vez, al arrancar, el menú «/» del bot |
| `DataRetentionService` | Borra cada hora lo que pasó de `Retention:Days` |
| `OnDemandHttpServer` | Abre el puerto HTTP solo si Telegram usa webhook |
| `VoiceModelDownloadService` | Al arrancar, si `Voice:Enabled`, empieza a bajar en segundo plano el modelo de Whisper que falte (no frena el arranque) |
| `LocalControlHostedService` | Atiende el canal local de administración mientras corre el bot; si no puede abrirlo, lo dice en el log y el bot sigue |

## Módulos de Application

| Módulo | Qué contiene |
|--------|--------------|
| `ChatInbound` | La entrada de cada mensaje (`ChatInboundAppService`): mención, acceso, comandos, entrega al tema de una sesión, el chat privado del owner a la sesión controlador (`HerdrControllerSessionManager` la encuentra), temas sin sesión y el aviso fuera de las sesiones |
| `ChatCommands` | Catálogo único de comandos (ayuda y menú de Telegram), su despacho (`ChatCommandManager`), comandos sobre una sesión (/si, /no, /k, /pantalla, /skills, /limpiar…), apertura de sesiones con /nuevo y los temas sin sesión (`UnboundTopicManager`: avisa una vez y ofrece abrir o vincular ahí una pestaña) |
| `Identity` | Identidades, roles, conversaciones permitidas, owners de bootstrap; `AccessAdminManager` con `/acceso` y sus botones; `AccessAdministrationManager` con las reglas para listar, aprobar, cambiar el rol, bloquear y desbloquear, que usan igual `/acceso` y el canal local |
| `LocalAdmin` | PIN de administración (`AdminPinFile`), sesiones en memoria (`AdminSessions`), estado del bot (`BotStatusManager`), el despacho de los pedidos del canal local (`LocalAdminRequestHandler`) y los textos en español que muestran la terminal y la app (`LocalAdminText`) |
| `Pairing` | Vincular con Telegram por deep link: códigos de un solo uso (`PairingCodes`), el estado de cada vinculación en memoria y lo que hace el bot al recibir `/start <código>` o al entrar a un grupo (`PairingCoordinator`), y la escritura de owners y grupo en `config.json` (`PairingConfigWriter`) |
| `HerdrSessions` | Lectura de pantallas, delegación, modo de permisos, avisos de actividad, botones «🔍 Pasos» y «📄 PDF» de cada turno (el callback lleva el id del transcript y su rango de bytes, sin guardar nada en la base) |
| `SessionTopics` | Sincronización herdr ↔ temas del foro de Telegram y a qué sesión pertenece un tema (`ConversationScopeResolver`) |
| `SessionMedia` | Adjuntos que van a una sesión (`.iaconector/inbox`), notas de voz transcritas con `IVoiceTranscriber` (el texto va a la sesión como un mensaje; si no se puede, la ruta del audio) y archivos que la sesión menciona en su respuesta |
| `Workspaces` | Repositorios conocidos, para elegir carpeta al abrir una sesión |

## Canal local de administración

`iaconector admin` y la [app de escritorio](DESKTOP.md) administran el bot que ya está corriendo: ves su estado y
decides quién tiene acceso. No hay una API HTTP para eso. El bot abre un canal que solo existe dentro del PC:

- **Windows**: una *tubería con nombre* (named pipe), `\\.\pipe\iaconector-admin-<huella>`. Es un buzón del sistema
  operativo entre programas del mismo PC. Se crea con `NamedPipeServerStreamAcl` y una lista de permisos propia: solo
  tu usuario de Windows puede abrirla, se niega a cualquier conexión que llegue por la red y la primera instancia se
  crea con `FirstPipeInstance`, así que si otro programa ya tomó ese nombre, el bot no lo comparte y avisa en el log.
  Mientras corre, siempre deja una instancia esperando antes de entregar la que acaba de conectarse, para que el nombre
  nunca quede libre entre una conexión y otra y ningún otro usuario pueda ocuparlo.
  El cliente se conecta con `PipeOptions.CurrentUserOnly`, que verifica que la tubería sea de tu usuario.
- **macOS y Linux**: un *socket Unix*, `control/admin.sock` dentro de la carpeta de la base. Es un archivo especial que
  hace de enchufe entre programas; la carpeta queda en `700` y el socket en `600`, así que solo tu usuario llega a él.

La *huella* sale de la carpeta donde está la base (`Database:Path`): dos copias del bot con bases distintas, como una
prueba y la instalada, nunca comparten canal. `LocalControl:Endpoint` cambia el nombre. Todo vive en
`IAConector.Infra.LocalControl` (transporte, nombre del canal y `LocalControlClient`); los contratos del protocolo
(`LocalControlRequest`, `LocalControlResponse`, operaciones y códigos de error) están en
`IAConector.Abstractions/LocalControl`, así cualquier cliente reutiliza el cliente y los contratos tal cual.

**Protocolo.** Cada pedido es un objeto JSON en una línea, en `snake_case`, con la versión (`"v": 1`, obligatoria), un
`id` que la respuesta repite y la operación (`op`):

```json
{"v":1,"id":"1","op":"pin.verify","pin":"2468"}
{"v":1,"id":"1","ok":true,"session":{"token":"…","expires_at":"…","idle_minutes":15}}
{"v":1,"id":"2","op":"access.approve","token":"…","person_id":"…","role":"reader"}
{"v":1,"id":"2","ok":false,"error":{"code":"protected","message":"Los owners de la configuración no se cambian desde aquí."}}
```

| Operación | Qué hace | Pide sesión |
|-----------|----------|-------------|
| `ping`, `status` | Responde; estado del bot: versión, PID, tiempo corriendo, Telegram (modo y conexión), herdr (responde, sesiones), controlador, solicitudes pendientes, si hay PIN y el último error del log | No |
| `pin.status`, `pin.set`, `pin.verify`, `pin.change` | Si hay PIN y si está en pausa; crearlo (solo si no existe); verificarlo; cambiarlo con el actual. Los tres últimos devuelven una sesión | No |
| `session.end` | Cierra la sesión | No |
| `people.list`, `people.pending` | Personas (hasta 100), con nombre, @usuario, canal, id del canal, rol, estado, última vez y si es owner | Sí |
| `access.approve`, `access.role`, `access.block`, `access.unblock` | Los cambios de acceso, con las reglas de `AccessAdministrationManager` | Sí |
| `pairing.start`, `pairing.status`, `pairing.cancel` | Vincular con Telegram: `kind` `owner` o `group` devuelve el deep link y cuándo vence; el estado (`waiting`, `needs_topics`, `needs_rights`, `done`, `expired`, `cancelled`, `error`) con el dueño o el grupo vinculado, si tiene temas y qué permisos faltan; cancelar | Con PIN, sí; sin PIN, solo si el bot arrancó sin owners, y `pairing.start` además solo mientras no se vincule ninguno |

Límites: un pedido de más de 64 KB se responde con `too_large` y se cierra la conexión; un JSON roto, sin versión o con
tipos equivocados recibe `bad_request` y la conexión sigue; una operación desconocida, `unknown_operation`; un error
dentro del bot, `internal` sin detalle (el detalle va al log). Una conexión sin pedidos se cierra a los 2 minutos, y un
pedido que empieza y no termina, a los 10 segundos. Se atienden hasta `LocalControl:MaxConnections` conexiones a la vez
(4); las demás esperan.

**PIN y sesiones.** El PIN (4 a 12 dígitos) se guarda como una huella PBKDF2-SHA256 con sal al azar y 600 000
iteraciones en `admin-pin.json`, junto a la base, en un archivo solo para tu usuario (`600` en Unix; en Windows, una
lista de permisos con solo tu usuario y sin herencia); se compara en tiempo constante. Tras 5 fallos seguidos hay una
pausa de 1 minuto que se dobla en cada pausa siguiente, hasta 24 horas; se guarda en el mismo archivo, así que reiniciar
el bot no la borra. Un PIN correcto abre una sesión: un token al azar que el bot guarda solo en memoria (su SHA-256, no
el token), que vence a los 15 minutos sin uso y a las 8 horas en total, y que muere si el PIN cambia o se borra (cada
sesión recuerda con qué PIN se abrió). `iaconector admin pin --reset` borra el archivo sin hablar con el bot, por eso
funciona con el bot apagado, y lo anota en `admin-audit.log`. El PIN no protege de un programa que ya corre con tu
usuario (ese puede leer la base); protege la administración de quien use el PC con tu sesión abierta.

**Reglas compartidas.** El canal y `/acceso` llaman al mismo `AccessAdministrationManager`: nadie cambia su propio
acceso ni el de un owner (los de `ChatAccess:Owners` siempre son de solo lectura), solo se dan los roles `reader` y
`operator`, aprobar es solo para pendientes y cambiar el rol solo para activos. Cada cambio queda en el log con quién lo
hizo (`local admin` desde el PC, el id del owner desde Telegram); los que se hacen desde el PC además se avisan a cada
owner de Telegram en su chat privado. Los cambios se aplican de a uno dentro del bot: si un botón de `/acceso` y el PC
tocan a la misma persona a la vez, el segundo ve lo que hizo el primero (el botón responde «Esto ya cambió») en vez de
pisarlo.

**Vincular con Telegram.** `pairing.start` crea un código de 24 bytes al azar (`RandomNumberGenerator`, en base64url
con el prefijo `iac`, 35 caracteres de los 64 que permite Telegram) y el enlace `t.me/<bot>?start=<código>` o
`?startgroup=<código>&admin=manage_topics+delete_messages`. El bot guarda solo su SHA-256, en memoria, lo compara en
tiempo constante, lo consume una sola vez y lo olvida a los 10 minutos; hay como máximo un código vivo por tipo (uno
nuevo cancela el anterior) y ninguno llega al log. Un código que llega al tipo de chat equivocado (el de dueño en un
grupo, el del grupo en un privado) se anula, porque pudo verlo alguien más. El sondeo de Telegram
(`TelegramUpdatePoller`) y el webhook le pasan primero cada update a `ITelegramPairingInbox`: `/start <código>` en un
privado registra al owner con `IChatIdentityManager.EnsureOwnerAsync` (activo de inmediato) y en `ChatAccess:Owners`;
en un grupo, consulta `getChat` (`is_forum`) y `getChatMember` del bot (`can_manage_topics`, `can_delete_messages`) y,
cuando el grupo tiene temas y el bot puede gestionarlos, lo guarda como `Telegram:ForumChatId` con el modo Forum
(antes no toca nada, así que omitir o cancelar no deja un grupo a medias). Telegram no avisa cuando alguien activa los
temas, así que el cliente pregunta el estado (la terminal cada 2 segundos, la app cada 3) y el bot vuelve a consultar
`getChat` como mucho cada 3; también sigue `migrate_to_chat_id` (un grupo básico que pasa a supergrupo al activar los
temas cambia de id) y `my_chat_member` (el bot sube a administrador o lo sacan), que por eso entra en
`allowed_updates`. `config.json` se lee al arrancar, así que lo que depende de él (avisos a owners, modo Forum) se
aplica con el reinicio que hacen la app y `iaconector vincular` al terminar (`restart_required`).

**Por qué no HTTP.** Un servidor HTTP en `127.0.0.1` lo puede abrir cualquier programa del PC, de cualquier usuario, y
también una página web que tu navegador visite (con trucos como el *DNS rebinding*); habría que agregarle
autenticación, CORS y protección CSRF, y el bot dejaría de cumplir que no abre puertos si no hay un webhook. La tubería
y el socket los protege el sistema operativo con los permisos de tu usuario, no se ven desde la red y no necesitan
ninguna dependencia fuera de .NET (`System.IO.Pipes`, `Socket` con `UnixDomainSocketEndPoint`, `System.Text.Json`).

## Persistencia

- SQLite en un solo archivo (`Database:Path`, por defecto en la carpeta de datos del usuario), tablas y columnas en
  `snake_case` (`UseSnakeCaseNamingConvention()`), sin esquemas.
- **Migraciones automáticas al arrancar** (`MigrateAsync()`): el archivo y su carpeta se crean si no existen.
- Modo WAL y `busy_timeout`: SQLite admite un solo escritor a la vez; el que llega segundo espera su turno. La cola
  toma cada trabajo dentro de una transacción de escritura (`BEGIN IMMEDIATE`), así que dos workers nunca se llevan el
  mismo.
- SQLite guarda las fechas como texto en un formato fijo: ordenar y comparar por fecha funciona, y al leerlas vuelven
  marcadas como UTC.
- `DataRetentionService` borra cada hora los trabajos terminados de la cola y las delegaciones a herdr terminadas
  antes de `Retention:Days`, y las solicitudes de acceso sin aprobar de más de 30 días.
- Consultas con Ardalis.Specification sobre `IRepositoryAsync<T>`.
- Auditoría de fechas en UTC aplicada por el `DbContext` al guardar.

Tablas: `chat_identities`, `chat_principals`, `chat_conversations`, `agent_jobs`, `session_topics`,
`herdr_delegations` (instrucciones a sesiones de herdr en curso, para retomarlas tras un reinicio) y
`herdr_transcript_marks`. La migración `RemoveAssistantTables` (diciembre de 2026) borró las del asistente que se
retiró: `chat_interactions`, `agent_sessions`, `agent_messages`, `agent_mode_states`, `mcp_server_configs` y
`tool_execution_audits`.

## Convenciones

| Elemento | Patrón |
|----------|--------|
| Lógica con reglas | `<Nombre>Manager` (`internal`, en Application) |
| Orquestación | `<Nombre>AppService` |
| Opciones | `<Sección>Options` con `SectionName`, enlazadas desde appsettings |
| JSON del canal local | `snake_case` (`LocalControlProtocol.Json`) |
| DI | Las clases terminadas en `Manager` o `AppService` se registran solas |

## Seguridad

- **Acceso al bot**: cerrado por defecto. Sin owners configurados no pasa nadie; los desconocidos quedan pendientes
  (máximo 20, se borran a los 30 días) y los owners los aprueban o bloquean con botones (`AccessButtons`, en memoria,
  con vencimiento y versión del estado de la persona) o con `/acceso`.
- **Administración local**: por el [canal local](#canal-local-de-administración), no por HTTP: solo tu usuario del
  sistema lo abre, y los cambios de acceso piden un PIN con pausa creciente tras los fallos.
- **HTTP de entrada**: solo el webhook de Telegram, con su secreto (ver [APP-SETTINGS.md](APP-SETTINGS.md#rutas-http)).
  No hay endpoints de administración, Swagger ni CORS. El puerto lo abre `OnDemandHttpServer` solo si Telegram usa
  webhook, y por defecto en `127.0.0.1`.
- **Archivos solo para tu usuario**: en macOS y Linux la base SQLite y `config.json` quedan en `600`.
- **Secretos**: el token del bot queda en tu `config.json` de usuario, que escriben `iaconector setup` y la app con
  `UserConfigSetup`. Fuera de eso, solo en appsettings locales (ignorados por git) o variables de entorno.
- Riesgos y pendientes: [Todo/RIESGOS-SEGURIDAD.md](Todo/RIESGOS-SEGURIDAD.md).
