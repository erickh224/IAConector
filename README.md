# IAConector

Puente entre Telegram y los agentes de Claude Code que corren en tu PC a través de herdr. Le escribes al bot desde el
teléfono y él le pasa tus mensajes a cada sesión, te trae sus respuestas, sus permisos y sus preguntas con botones, y
te avisa cuando terminan. Cada sesión tiene su tema en un grupo de Telegram. No usa ninguna API de IA de pago: el
trabajo lo hace Claude Code con tu sesión iniciada.

## Instalación en 3 pasos

En Windows, la forma recomendada es el instalador `IAConectorApp-win-Setup.exe`: trae la app de escritorio y el bot,
se actualiza desde una carpeta y ofrece instalar herdr y Claude Code con tu permiso. Se arma con
`scripts\package\package-windows.ps1` ([docs/INSTALACION.md](docs/INSTALACION.md#windows-con-instalador-app-de-escritorio-y-actualizaciones)).

El paquete de terminal, para Windows, macOS y Linux, sin .NET ni base de datos que instalar (es un archivo local que se crea solo). Necesitas
[herdr](https://herdr.dev) y Claude Code con la sesión iniciada.

1. **Consigue** el paquete de tu sistema: `iaconector-win-x64.zip`, `iaconector-osx-arm64.tar.gz` (Apple Silicon),
   `iaconector-osx-x64.tar.gz`, `iaconector-linux-x64.tar.gz` o `iaconector-linux-arm64.tar.gz`, y descomprímelo. Hoy
   no hay versiones en la página de Releases: el paquete se arma en local con `scripts/publish.ps1` o
   `scripts/publish.sh` ([Armar los paquetes](docs/INSTALACION.md#armar-los-paquetes)). Releases llegará cuando se
   publique el primer tag `v*`.
2. **Instala**: `powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1` en Windows, o
   `sh iaconector-<sistema>/install.sh` en macOS y Linux. La configuración guiada te pide el token del bot, detecta tu
   grupo con un mensaje que escribes y pregunta tu carpeta de repos. Sin escribir ids: `iaconector vincular` (dueño y
   grupo) o la app de escritorio, con códigos QR.
3. **Habla con el bot**: corre `iaconector` y escribe `/ayuda` en el tema General del grupo.

Con `-Autostart` / `--autostart` (o después, con `iaconector autostart on` o el interruptor de la app de escritorio)
queda corriendo solo al iniciar sesión y vuelve si se cae (Programador de tareas con un supervisor que lo relanza en
segundos, launchd o systemd). `iaconector status`, `restart` y `stop` lo revisan, lo reinician o lo detienen;
`iaconector autostart on|off|status` lo activa, lo quita o dice cómo está; `iaconector notify <tema>
"<texto>"` te avisa en un tema del grupo desde un script. El log rota solo (5 archivos de 5 MB). Detalle,
desinstalación e instalación manual desde el código: **[docs/INSTALACION.md](docs/INSTALACION.md)**.

## Qué puede hacer

| Área | Qué hace |
|------|----------|
| Canal | Telegram: chat privado y un supergrupo con temas (modo Forum). Fuera de las sesiones el bot responde comandos; en tu chat privado, lo que no es comando le llega a la sesión controlador, si está activa (ver «Sesión controlador») |
| Control de acceso | Owners por configuración, roles (`reader`, `operator`, `owner`); un desconocido queda pendiente y el owner lo aprueba o lo bloquea con botones en Telegram (`/acceso`). Hoy las sesiones son solo del owner: los comandos de sesión, escribir en un tema y escribirle a la sesión controlador por privado. `reader` y `operator` solo pueden usar `/quiensoy`, `/ayuda` y `/version`, y no se diferencian entre sí |
| Administración desde el PC | `iaconector admin` muestra el estado del bot y aprueba, cambia de rol, bloquea o desbloquea personas desde una terminal, protegido por un PIN, por un canal local (tubería con nombre en Windows, socket Unix en macOS y Linux) que no abre ningún puerto; los owners reciben un aviso en Telegram de cada cambio |
| Vincular con Telegram | Configura el bot sin escribir ids: un QR te registra como dueño y otro agrega el bot como administrador a tu grupo, que avisa en vivo si faltan los temas o el permiso de gestionarlos. Los códigos son de un solo uso y vencen a los 10 minutos. Con `iaconector vincular` en la terminal (dueño y grupo) y en la configuración guiada de la app de escritorio, que además trae un QR que abre @BotFather para crear el bot ([docs/INSTALACION.md](docs/INSTALACION.md#vincular-con-telegram-con-códigos-qr)) |
| App de escritorio | `IAConector.Desktop`: una ventana para Windows, macOS y Linux; en Windows se instala y se actualiza con Velopack, junto con el bot. La primera vez es un asistente paso a paso (bot, dueño, grupo y espacio de trabajo, con QR) que retoma donde lo dejaste; después, un panel con **Inicio** (estado del bot, iniciar, reiniciar, detener, abrir el log), **Personas** (acceso con PIN) y **Configuración** (cambiar una parte sin repetir todo, actualizaciones, tema claro u oscuro, configuración manual). Es otro cliente del mismo bot, por el canal local, sin reglas propias ([docs/DESKTOP.md](docs/DESKTOP.md)) |
| herdr | Lista sesiones, lee su pantalla, les escribe, cambia el modo de permisos y avisa cuando un agente termina o pide permiso |
| Modo Forum (Telegram) | Un supergrupo con temas: General es la vista global y cada sesión de herdr tiene su tema, que se crea, renombra, cierra y reabre solo. En el tema llegan con botones los permisos que pida la sesión (si escribes mientras espera uno, vuelve el diálogo) y sus preguntas (AskUserQuestion: una opción por botón; en las de varias opciones, casillas ☑/☐ y «Enviar», o «Siguiente» si vienen más preguntas; «Otro…» te pide el texto y tu siguiente mensaje en esa conversación, antes de 5 min, se escribe como respuesta (si la pregunta ya se respondió por otro lado, tu mensaje sigue su camino normal; si el campo ya tiene texto escrito en la terminal, no se escribe encima); con varias preguntas llegan una tras otra y al final «Enviar respuestas»; si la pregunta es de una skill que mandaste con su botón de `/skills <n>` desde General o el privado, llega ahí y también al tema, con los mismos botones; el texto libre en General no le llega a ninguna sesión: el bot te responde cómo seguir; en tu chat privado le llega a la sesión controlador), los turnos escritos en la terminal (completos, desde el transcript), «escribiendo…» y un avance en los turnos largos. Bajo cada turno terminado (de la terminal o pedido desde el chat) van «🔍 Pasos», si usó herramientas, con la lista de tools y lo que tocó cada una, y «📄 PDF», si la respuesta trae tablas, código o es larga, que la arma como PDF en este equipo con Edge o Chrome (ver `Pdf` en [APP-SETTINGS](docs/APP-SETTINGS.md)); solo el owner los usa y siguen sirviendo tras reiniciar el bot mientras exista el transcript |
| Sesión controlador | Con `Herdr:Controller:Enabled`, siempre hay una pestaña de herdr con Claude Code (`controlador` por defecto; con `Herdr:Controller:Name` vacío, el nombre del bot de Telegram) para pedirle desde su tema lo que no tiene comando. Si falta dos revisiones seguidas (al prender el PC o si la cerraste), el bot la vuelve a abrir en su carpeta, dentro de `Herdr:AllowedRootPath`, y acepta solo el aviso de confianza de Claude Code. Siempre es writable y tiene su tema como cualquier sesión. Si queda una pestaña con ese nombre pero sin Claude (por ejemplo, tras un `/exit`), a las dos revisiones vuelve a arrancar Claude en ella, siempre que su terminal siga en la carpeta de la sesión controlador; si no está ahí o Claude no arranca, no la toca y abre otra. **Tu chat privado con el bot es su segunda puerta** (`Herdr:Controller:AnswerPrivateChat`, `true` por defecto): el texto, los adjuntos y las notas de voz (con su «🎙️ Entendí: …») que le escribes al bot por privado, si eres owner, le llegan igual que desde su tema, con las mismas reacciones y la misma cola, y su respuesta vuelve al privado, como respuesta a tu mensaje. Ese turno no se repite en su tema, como pasa con todo lo que se le pide desde otro chat; sus permisos llegan con botones al privado y sus preguntas (AskUserQuestion), al privado y también al tema. Los comandos del bot siguen siendo comandos; cualquier otro `/comando` (también los que el bot solo atiende en un tema, como `/monitor`) va a la sesión controlador tal cual, como en su tema. Si la sesión controlador no está abierta cuando le escribes (por privado o en su tema), el bot responde «⏳ Abriendo <nombre>…», la abre en ese momento sin esperar la revisión y le entrega el mensaje cuando Claude está listo; si no logra abrirla, te dice por qué y que tu mensaje no le llegó. Si su configuración no sirve o herdr no responde, por privado te dice que «<nombre>» no está disponible y no le entrega nada; en General y en los grupos sigue el aviso de siempre |
| Archivos al agente | En el tema de una sesión (o en tu chat privado, para la sesión controlador), una foto, documento, audio o video (hasta 20 MB, el tope de Telegram) se guarda en `.iaconector/inbox` de la carpeta de la sesión y el agente recibe su ruta junto con la leyenda. Un álbum llega en un solo mensaje, antes que el texto que escribas después. El bot no toca ningún `.gitignore`: si no quieres que `.iaconector` termine en un commit, ignóralo tú. Si la carpeta de la sesión está fuera de `Herdr:AllowedRootPath`, se guarda en `inbox/<terminal>` dentro de la carpeta local de IAConector (`%LOCALAPPDATA%\IAConector` en Windows, `~/Library/Application Support/IAConector` en macOS, `~/.local/share/IAConector` en Linux) |
| Notas de voz | En el tema de una sesión (o en tu chat privado, para la sesión controlador), una nota de voz de Telegram se guarda como cualquier audio y se transcribe en este PC con Whisper (whisper.cpp, sin API de pago: el audio no sale del equipo; español por defecto). El bot responde a la nota con «🎙️ Entendí: …» y le entrega a la sesión el texto, con la leyenda si la trae, igual que si lo hubieras escrito, sin pedir confirmación. Si la transcripción está apagada, el modelo todavía se está bajando o falla, la sesión recibe la ruta del audio como antes y la respuesta dice por qué. El modelo (`ggml-small`, ~466 MB) se baja solo, una vez, al primer arranque; un audio que no es nota de voz va como archivo. Ver `Voice` en [APP-SETTINGS](docs/APP-SETTINGS.md) |
| Archivos del agente | Si la respuesta final de un agente (de una tarea pedida desde el chat o de un turno escrito en la terminal que se reenvía a su tema) menciona imágenes (png, jpg, gif, webp) o PDF locales, por ruta absoluta o relativa a su carpeta, llegan después del texto y sin sonido: hasta 5, de hasta 10 MB cada una. Solo salen archivos dentro de `Herdr:AllowedRootPath` o de la carpeta de la sesión, ya resueltos los `..` y los enlaces, y cuyo contenido es de verdad una imagen o un PDF |
| Datos | Personas, roles, temas de sesiones y la cola de mensajes en un archivo SQLite local; lo terminado se borra solo pasados `Retention:Days` (7 por defecto) |
| Cola durable | Cada mensaje entra a una cola en base de datos con concurrencia; si el proceso se cae, se retoma al volver |

Comandos del chat: `/ayuda` lista todos y el bot publica su menú «/» en Telegram al arrancar. En General los comandos
de una sesión llevan su número (`/pantalla 3`); en el tema de la sesión van sin número. Todos los de la tabla, salvo
`/quiensoy`, `/ayuda` y `/version`, son solo para el owner.

| Comando | Qué hace |
|---------|----------|
| `/nuevo` | `/nuevo <carpeta o repo> [nombre]` abre una sesión de Claude Code en esa carpeta (dentro de `Herdr:AllowedRootPath`) y le crea su tema; si lo escribes en un tema que creaste a mano y no tiene sesión, la sesión queda en ese tema. Solo owner y con `Herdr:AllowCreateSessions`. En el tema de una sesión, igual que `/limpiar` |
| `/agentes`, `/sesiones` | Las sesiones con su estado; `/agentes` pone primero las que esperan permiso y trae un botón a cada tema |
| `/pantalla`, `/leer <número> [líneas]` | La pantalla actual de la sesión; `/leer` acepta cuántas líneas leer |
| `/monitor` | Lo que se ve en ese tema. `/monitor 10-200` fija cuántas líneas leen `/pantalla`, `/leer`, el botón «👀 Ver» y la respuesta final o el aviso de fin cuando salen de la pantalla (sin transcript); `/monitor avance on\|off` prende o apaga el mensaje de avance que se edita cada minuto en los turnos largos (si lo apagas a mitad de un turno, deja de editarse y al terminar igual queda con el resumen). `/monitor` solo muestra cómo está. Se pierde al reiniciar |
| `/si` (`/sí`, `/yes`), `/no` | Responde el permiso que está en pantalla (relee la pantalla antes; si la sesión no espera nada o te está haciendo una pregunta, no hace nada). `/si` elige el sí que no amplía permisos (nunca «don't ask again», «auto-accept» ni «bypass»); si solo hay de esos, no responde y te muestra las opciones para `/k` |
| `/parar` (`/stop`) | Manda Esc: corta lo que esté haciendo el agente |
| `/k <teclas>` | Teclas sueltas, hasta 10 por vez: `enter`, `esc`, `tab`, `shift+tab`, flechas (`up`, `down`, `left`, `right` o `arriba`, `abajo`, `izquierda`, `derecha`), `ctrl+c`, `space` o `espacio`, `1` a `9` |
| `/ultimo` (`/último`) | Vuelve a mandar la última respuesta completa del agente |
| `/skills [filtro]` | Las skills de Claude Code de la sesión, con un botón que le manda `/<skill>` (hasta 20; filtra para ver otras) |
| `/limpiar`, `/resumir` | Mandan `/clear` (con confirmación) y `/compact` al agente |
| `/modo [auto\|manual]` | Ve o cambia el modo de permisos de la sesión |
| `/quiensoy` | Tu identidad y tu rol |
| `/ayuda` (`/help`, `/start`) | La lista de comandos. En el tema de una sesión, `/help` y `/start` van al agente |
| `/acceso [pendientes]` | Solo owner, en el chat privado: quién usa el bot, con botones para aprobar, cambiar el rol o bloquear |
| `/version` (`/versión`) | En General: la versión de IAConector que está corriendo (también sale al final de `/ayuda`) |

En el tema de una sesión, lo demás va al agente: un `/comando` que no es del bot (`/compact`, `/help`, una skill) va tal
cual, y con `//` va al agente aunque el bot tenga uno igual (`//limpiar` llega como `/limpiar`). El mensaje entregado se
marca con 👀; si respondes o citas otro mensaje, el agente recibe esa cita como contexto, y su respuesta final llega
como respuesta a tu mensaje.

## Qué no hace (límites conocidos)

- **No es un servicio en la nube.** Vive en tu PC: si el PC se apaga, el bot no responde. Si el proceso se cae,
  el arranque automático opcional lo vuelve a levantar ([INSTALACION.md](docs/INSTALACION.md#arranque-automático-opcional)).
- **Una sola instancia.** Con polling de Telegram, dos procesos a la vez chocan (error 409). En un mismo PC lo
  impide un candado: la segunda sale con código 3. Entre PCs distintos, el candado no alcanza.
- **Necesita la máquina local** con Claude Code y herdr instalados; no corre en un contenedor ni en la nube.
- **No es un asistente de chat.** El bot no responde por sí mismo: fuera del tema de una sesión responde comandos y, a
  lo demás, un aviso de cómo llegar a una sesión. La excepción es tu chat privado, que va a la sesión controlador
  (Claude Code en tu PC, no una API de pago): para preguntas sueltas, escríbele ahí o en su tema.
- **Solo Telegram.** WhatsApp y Google Chat salieron del producto (ver [Código retirado](#código-retirado)).
- **Borrar un tema en Telegram no toca herdr.** La sesión sigue viva; el bot recrea el tema una vez y, si lo
  vuelves a borrar, lo deja en silencio.
- **Un tema sin sesión no hace nada solo.** Si creas un tema a mano y escribes en él, el bot avisa una vez (y otra vez cada 6 horas) que el tema no tiene sesión; al owner le avisa aparte, aunque
  otra persona haya escrito antes, para que vea los botones. Al owner, con
  `Herdr:AllowCreateSessions`, le ofrece «Abrir sesión aquí»: eliges la carpeta con un botón (las de las sesiones
  abiertas, los repos conocidos y las carpetas recientes de `Herdr:AllowedRootPath`) o la escribes, y la pestaña nueva
  queda en ese tema, sin crear otro. También ofrece vincular ahí una pestaña de herdr que se quedó sin tema (porque
  borraste el suyo). El tema toma el nombre de siempre, `<workspace> · <pestaña>`; si abres la sesión ahí, la pestaña
  lleva el nombre que le diste al tema.
- **Límites de Telegram**: los mensajes largos se parten (4096 caracteres) y solo el primero suena; en grupos se respetan
  ~20 mensajes por minuto. El bot solo puede bajar archivos de hasta 20 MB.

## Stack

| Capa | Tecnología |
|------|------------|
| Runtime | .NET 10, Worker Service (Generic Host con hosted services; Kestrel solo si Telegram usa webhook); se distribuye como ejecutable autocontenido de un solo archivo para Windows, macOS y Linux |
| Persistencia | SQLite en un solo archivo (sin servidor ni Docker), EF Core (snake_case), Ardalis.Specification; migraciones automáticas al arrancar |
| Integraciones | Telegram Bot API (long polling o webhook, temas de foro), herdr CLI, Claude Code (sus transcripts) |
| App de escritorio | Avalonia, CommunityToolkit.Mvvm, QRCoder; instalador y actualizaciones con Velopack |
| Pruebas | xUnit, AwesomeAssertions, Moq |

## Estructura

```
IAConector.sln
├── IAConector.Worker              → El ejecutable (Worker Service): subcomandos, composition root, hosted services (polling, cola, watchers) y HTTP bajo demanda
├── IAConector.Desktop             → App de escritorio (Avalonia): estado, configuración guiada y acceso con PIN, por el canal local
├── IAConector.Application         → Casos de uso por módulo (ChatInbound, ChatCommands, Identity, HerdrSessions, SessionTopics, ...)
├── IAConector.Domain              → Entidades
├── IAConector.Abstractions      → Contratos (ports) compartidos
├── IAConector.Infra.EntityFramework    → SQLite + EF Core + migraciones
├── IAConector.Infra.Herdr              → Cliente de la CLI de herdr
├── IAConector.Infra.LocalControl       → Canal local de administración (tubería o socket Unix) y su cliente
├── IAConector.Infra.Telegram           → Canal Telegram, configuración guiada y vinculación
├── IAConector.Infra.Documents          → Respuestas de una sesión a PDF (Edge o Chrome sin interfaz)
└── IAConector.Tests               → Pruebas unitarias, de la app de escritorio y de punta a punta del canal local
```

La base salió de una plantilla en capas: `Application` no referencia `IAConector.Infra.*`, y `Worker` y `Desktop` son
los únicos lugares que arman las dependencias (cada uno las suyas). Detalle en [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Desde el código

```powershell
cd IAConector.Worker
Copy-Item appsettings.template.json appsettings.Development.json   # completar según docs/INSTALACION.md
cd ..
dotnet build IAConector.sln
dotnet test IAConector.sln
dotnet run --project IAConector.Worker --launch-profile worker
dotnet run --project IAConector.Desktop                        # la app de escritorio
```

En el log debe aparecer `Telegram polling iniciado desde el offset …`. Con Telegram por polling la app no abre ningún puerto: solo lo hace
si Telegram usa webhook, y por defecto solo en `127.0.0.1` (sección `Http` de
[APP-SETTINGS.md](docs/APP-SETTINGS.md)). No hay base que instalar: al arrancar, el bot crea o actualiza
`iaconector.db` en la carpeta de datos del usuario (ver [INSTALACION.md](docs/INSTALACION.md), sección 2).

## Configuración y secretos

- `IAConector.Worker/appsettings.template.json` trae las claves principales, sin credenciales. Es el único appsettings
  que va al repo. No trae todas: las demás tienen su valor por defecto en el código (ver
  [APP-SETTINGS.md](docs/APP-SETTINGS.md)), y `Updates:Source` no va en la plantilla a propósito, porque es de cada PC.
- `appsettings.json`, `appsettings.Development.json` y `appsettings.Production.json` de `IAConector.Worker` están en
  `.gitignore`: se crean copiando el template y se quedan en tu máquina.
- Además lee tu `config.json` de usuario, el que escribe `iaconector setup` (`%APPDATA%\IAConector`,
  `~/Library/Application Support/IAConector` o `~/.config/IAConector`): pisa a `appsettings.json` y lo pisan
  `appsettings.<Entorno>.json` y las variables de entorno. Vive fuera del repo y, en macOS y Linux, con permisos `600`.
- Nunca subas el token del bot ni el secreto del webhook.

## Documentación

| Documento | Contenido |
|-----------|-----------|
| [docs/INSTALACION.md](docs/INSTALACION.md) | Instalador de Windows con la app y actualizaciones (Velopack), SmartScreen, desinstalar, herdr y Claude Code con tu permiso, instalador por sistema, releases, configuración guiada, vincular con Telegram por QR, arranque automático y supervisor (`autostart`, `run --supervised`, `status`, `restart`, `stop`), log, `iaconector notify`, `iaconector admin` y el PIN, paquetes; y la instalación manual: bot, grupo con temas, permisos y appsettings |
| [docs/PRODUCTO.md](docs/PRODUCTO.md) | Estado por área y lo que viene |
| [docs/DESKTOP.md](docs/DESKTOP.md) | La app de escritorio: pantallas, cómo habla con el bot, cómo probarla y licencias |
| [docs/APP-SETTINGS.md](docs/APP-SETTINGS.md) | Qué hace cada sección de configuración y las rutas HTTP |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Capas, flujo de un mensaje, módulos y persistencia |
| [docs/PREREQUISITES.md](docs/PREREQUISITES.md) | SDK y herramientas de desarrollo |
| [docs/UNIT-TESTING.md](docs/UNIT-TESTING.md) | Pruebas unitarias |
| [docs/CODE-STYLE.md](docs/CODE-STYLE.md) | Formato y convenciones |
| [docs/Todo](docs/Todo) | Planes, backlog y riesgos de seguridad |
| [docs/PROPUESTA-COMERCIAL.md](docs/PROPUESTA-COMERCIAL.md) | Propuesta comercial (documento histórico) |

## Código retirado

En diciembre de 2026 el producto se recortó a lo que se usa: Telegram ↔ sesiones de Claude Code en herdr. Salieron los
canales WhatsApp y Google Chat, el asistente general sobre la API de Anthropic (con su historial, la política y la
auditoría de tools y los botones de aprobación), MCP, el modo agente con Claude Code local, el conocimiento local, la
transcripción de voz con OpenAI (las notas de voz se transcriben ahora en el PC, con Whisper), Elastic APM, los archivos de Docker y los restos de PostgreSQL. Después salieron
también el radar de sesiones, que solo usaba el asistente, y el adaptador de webhook genérico de los canales retirados.

Nada se perdió:

- El tag **`archivo/antes-del-recorte`** marca el último commit con todo eso, compilando y con sus pruebas en verde.
- El repo local **`IAConector-referencias`** (junto a este, en `repos personal`) guarda los módulos retirados en
  `modules/<nombre>/` con sus pruebas y un README: qué hacía, qué puertos implementaba, sus claves de configuración, sus
  paquetes y licencias, y cómo volver a conectarlo. No todo tiene carpeta propia: el radar de sesiones está dentro de
  `modules/asistente-api` y el adaptador de webhook genérico, en `modules/whatsapp` y `modules/google-chat`. Los planes
  y la propuesta de esa época están en `docs/planes`.
- La base se actualiza sola al arrancar: la migración `RemoveAssistantTables` borra las tablas de esas funciones
  (historial del asistente, modo agente, MCP y auditoría de tools). Personas, roles, temas y la cola no se tocan.
