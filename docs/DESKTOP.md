# App de escritorio

`IAConector.Desktop` es una ventana para manejar el bot sin terminal: ves si está corriendo, lo inicias, reinicias o
detienes, vinculas tu Telegram con códigos QR (o haces la configuración a mano) y decides quién tiene acceso. Corre en Windows, macOS y Linux.

No es un segundo bot. No abre la base, no habla con Telegram por el chat ni tiene reglas propias: es otro cliente,
igual que `iaconector admin`, `iaconector setup` y `iaconector status`, y usa el mismo código que ellos. Si el bot no
está instalado o no está corriendo, la app abre igual y te dice qué falta.

```powershell
dotnet run --project IAConector.Desktop
```

El ejecutable se llama `iaconector-desktop`. En Windows se instala con `IAConectorApp-win-Setup.exe`, que trae la app y
el bot juntos y se actualiza desde una carpeta (lo arma `scripts\package\package-windows.ps1`; ver
[INSTALACION.md](INSTALACION.md#windows-con-instalador-app-de-escritorio-y-actualizaciones)). En macOS y Linux, por ahora,
se corre desde el código.

## Pantallas

| Pantalla | Qué hace |
|----------|----------|
| **Inicio** | Lo mismo que `iaconector admin estado`, renovado cada 5 segundos. Arriba, una frase con el estado («El bot está funcionando», «El bot está detenido» o «El bot no responde» si su proceso sigue vivo), desde cuándo corre y la versión, con **Iniciar** o **Reiniciar** y el menú **Más** («Detener el bot», «Abrir el log»). **Reiniciar** y **Detener** hacen lo mismo que `iaconector restart` y `stop` (por el arranque automático si está instalado, o el proceso si no); **Detener** pide confirmación en un diálogo. Con el bot corriendo, cuatro tarjetas: Telegram (bot, dueño y grupo), herdr (carpeta y sesiones), asistente central y solicitudes pendientes con **Revisar**, que abre Personas filtrada por pendientes. El último error dice hace cuánto pasó y se puede copiar. Si falta parte de la configuración, lo dice y la acción principal pasa a ser **Continuar la configuración guiada**. «Detalles técnicos» guarda la versión instalada (y si vino del instalador de Windows), PID, si el arranque automático está activado, en pausa o apagado, si hay un supervisor corriendo (y su PID), y las rutas de configuración, log y datos |
| **Asistente** | El asistente del primer uso, sin escribir ids: ocupa toda la ventana mientras falte el token, un dueño, el grupo (o elegir solo el chat privado) o la carpeta de trabajo, y retoma en el primer paso pendiente. **Bienvenida** («Conecta tus sesiones de Claude Code con Telegram»): qué necesitas y, en «Herramientas en este PC», si herdr y Claude Code están en el PATH (si faltan, lo avisa y deja seguir); a la que falte le ofrece **Instalar…**, que muestra el comando oficial exacto y solo lo corre con **Instalar ahora** ([detalle](INSTALACION.md#herdr-y-claude-code-instalados-con-tu-permiso)), y después vuelve a revisar. **Bot**: un QR que abre @BotFather, las instrucciones de `/newbot` y el token en un campo oculto que se revisa mientras escribes y se valida con Telegram (`getMe`); si ya hay un bot guardado, puedes seguir con ese. **Encender** («Encendiendo tu bot»): guarda el token, inicia o reinicia el bot y espera a que responda con Telegram activo; si no encuentra el programa, explica cómo instalarlo. **Tú**: un QR y «Copiar enlace» que muestran en cuanto tocas Iniciar que quedaste como dueño. **Grupo**: un QR que agrega el bot como administrador, con una lista en vivo de lo que falta (agregarlo, los temas, «Gestionar temas» y, opcional, «Eliminar mensajes»); en «¿No puedes escanear?» están la detección anterior con un mensaje (abre la configuración manual) y seguir solo con el chat privado. **Espacio**: carpeta de trabajo, asistente central y, en «Opciones avanzadas», sesiones con escritura. **Protege la administración**: crear el PIN, opcional, si todavía no existe. **Listo**: un resumen con «Cambiar» por fila, y «Guardar y reiniciar el bot». Los códigos se consultan cada 3 s, muestran cuánto falta para que venzan, se regeneran al vencer y se cancelan al ir atrás o salir. Cada paso nuevo entra con un fundido y sube 8 px en 200 ms, sin mover nada de lugar. `Enter` hace la acción principal del pie desde que usas la ventana (un clic o una tecla que no sea `Enter`); en una ventana recién abierta no avanza, para que un `Enter` que venía de otra ventana no te saque de «Bienvenida». Pide el PIN si existe; si no existe y ya hay un dueño, te pide crearlo antes de vincular el grupo. Paso a paso, qué es un deep link y un QR: [INSTALACION.md](INSTALACION.md#vincular-con-telegram-con-códigos-qr) |
| **Configuración manual** | Los pasos de `iaconector setup`: token del bot validado con Telegram (`getMe`), detección del grupo con temas con un mensaje que escribes en él, carpeta de trabajo, sesiones a las que el bot puede escribir, y nombre del asistente central. Si ya hay un token guardado, puedes seguir con ese bot sin volver a escribirlo. Guarda el mismo `config.json` que la terminal y al final ofrece reiniciar el bot para que lo tome |
| **Personas** | Protegida con el PIN de administración, en una tarjeta centrada. Si todavía no hay PIN, lo crea; si hubo muchos fallos, muestra cuánto falta para volver a probar. Busca por nombre o @usuario (sin importar mayúsculas ni tildes) y filtra por Todas, Pendientes, Activas o Bloqueadas, con el conteo de cada una. Cada fila muestra iniciales, nombre, rol, estado y última actividad; las pendientes tienen **Aprobar como lector** (con operador en el desplegable) y **Bloquear**, las activas cambian de rol o se bloquean desde **⋯**, y las bloqueadas se desbloquean. Bloquear pide confirmación. En ventanas angostas todas las acciones pasan al menú **⋯**. Los dueños de `ChatAccess:Owners` se ven pero no se tocan. Cada cambio pasa por el bot, con las mismas reglas de `/acceso`, y los dueños reciben el aviso en Telegram |
| **Configuración** | Cada parte de la configuración con su valor actual: bot, dueños, grupo, carpeta de trabajo, sesiones a las que el bot puede escribir y asistente central. **Cambiar…** abre solo ese tramo del asistente (en Dueños, el botón dice «Agregar dueño» o, si no hay ninguno, «Vincular dueño»; la carpeta, las sesiones con escritura y el asistente central se cambian juntos con **Cambiar…** de la tarjeta «Espacio de trabajo») y, al volver, avisa que hay que reiniciar el bot (con **Reiniciar ahora**). El interruptor de [arranque automático](#arranque-automático). **Actualizaciones**: la versión instalada, la carpeta de donde se actualiza, la carpeta del programa (fila «Programa»), **Buscar actualizaciones** y **Actualizar y reiniciar** (ver [Actualizaciones](#actualizaciones)). También el tema de la app (Sistema, Claro u Oscuro) y **Reducir el movimiento**, que quita la animación entre pasos del asistente, los comandos para cambiar o borrar el PIN, versión y rutas, **Repetir la configuración guiada** y la **Configuración manual** |

Mientras falte el bot, el dueño, el grupo o la carpeta de trabajo, la ventana muestra solo el asistente de
configuración, sin barra lateral; al salir de él («Salir y terminar después») vuelve al panel. La barra lateral
(Inicio, Personas con el número de solicitudes pendientes, Configuración) se adapta al ancho: con texto desde 1008 px,
íconos con el nombre debajo entre 720 y 1007 px, y solo íconos por debajo. `Ctrl+1`, `Ctrl+2` y `Ctrl+3` cambian de
pantalla. Al cambiar de pantalla con un clic, con `Ctrl+número` o con un botón, el foco pasa al título de la página
para que el lector de pantalla lo anuncie; con las flechas dentro de la barra, el foco se queda en la barra. El título
lleva el nombre de tu asistente central y el pie, la versión de la app. La ventana abre con 1040x720 o con el 90 % del
área de trabajo si la pantalla es más chica (mínimo 640x480). Se abre una sola ventana: si la lanzas otra vez, la
segunda trae al frente la que ya estaba y sale.

### Secretos y PIN

- El token del bot se escribe en un campo de contraseña, nunca se muestra de vuelta ni va a un log, y se borra del
  formulario apenas se valida o se guarda.
- El PIN tampoco se guarda: se manda al bot y el campo se limpia. La app solo conserva el *token* de sesión que el bot
  devuelve, en memoria. La pantalla se vuelve a bloquear con el botón **Bloquear administración**, cuando la sesión pasa
  `SessionIdleMinutes` sin uso (15 por defecto), a las 8 horas, o si el bot responde que la sesión ya no vale. Al
  bloquear, la app le avisa al bot que cierre la sesión.
- Para cambiar el PIN o borrarlo si lo olvidaste, usa la terminal: `iaconector admin pin` y
  `iaconector admin pin --reset`.

## Arranque automático

En **Configuración**, la tarjeta «Arranque automático» tiene un interruptor, «Encender solo y volver a levantarlo si se
cae», con una línea que explica cómo lo hace en tu sistema:

| Sistema | Lo que dice |
|---------|-------------|
| Windows | Con el Programador de tareas de Windows: lo enciende al iniciar sesión y, si se cae, lo vuelve a levantar en segundos. |
| macOS | Con launchd de macOS: lo enciende al iniciar sesión y lo vuelve a levantar si se cae. |
| Linux | Con systemd de tu usuario: lo enciende al iniciar sesión y lo vuelve a levantar si se cae. |

Prenderlo o apagarlo hace lo mismo que `iaconector autostart on` y `off`, con el mismo código
(`AutostartPlanner`, ver [INSTALACION.md](INSTALACION.md#arranque-automático-opcional)). Como **Iniciar** y **Detener**,
no pide el PIN: lo cuida tu sesión del sistema, igual que la terminal. Debajo del interruptor dice el estado:

| Estado | Interruptor | Qué muestra |
|--------|-------------|-------------|
| Apagado | No | «Apagado» |
| Activado | Sí | «Activado» |
| En pausa (lo detuviste) | Sí | «En pausa» y un aviso. En Windows: «Detuviste el bot: vuelve cuando lo inicies desde Inicio.» En macOS y Linux: «El bot está detenido: vuelve cuando lo inicies desde Inicio o al iniciar sesión otra vez.» |
| Tarea de una versión anterior (Windows, sin supervisor) | Sí | Aviso «Tarea de una versión anterior» con **Actualizar**, que la vuelve a registrar |
| Error | Vuelve a donde estaba | Un `InlineMessage` de error con el motivo (por ejemplo, el paso que falló y lo que respondió `schtasks`) |

«En pausa» es el arranque automático instalado pero detenido por **Detener** (o `iaconector stop`): en Windows la tarea
queda desactivada hasta que inicies el bot; el interruptor sigue en Sí porque no se desinstaló nada. Apagarlo deja
corriendo el bot que esté corriendo, pero ya no vuelve solo. Mientras cambia, el interruptor se desactiva y dice
«Activando…» o «Apagando…». El estado se lee al abrir Configuración; en Inicio, «Detalles técnicos» lo revisa cada 30 s.

Con un bot de prueba (`Bot:InstanceLockPath` en otra carpeta), el interruptor no cambia nada y lo explica: el
arranque automático es uno solo y maneja el bot de la carpeta por defecto.

## Actualizaciones

En **Configuración**, la tarjeta «Actualizaciones» usa [Velopack](https://velopack.io) (`UpdateManager` con una
carpeta local, `SimpleFileSource`). La carpeta sale de `Updates:Source` (por defecto
`%USERPROFILE%\IAConector-actualizaciones`).

| Estado | Qué muestra |
|--------|-------------|
| Sin instalador | «Sin instalador» y un aviso: esta copia no se actualiza sola (por ejemplo, con `dotnet run`) |
| Lista | «Busca si hay una versión nueva…» y **Buscar actualizaciones** |
| Buscando | «Buscando actualizaciones…»; los botones se desactivan |
| Al día | «Tienes la última versión.» |
| Disponible | «Hay una versión nueva: X.» y **Actualizar y reiniciar** |
| Descargando | «Descargando la versión X… N %» con una barra |
| Aplicando | «Deteniendo el bot y aplicando la actualización…»; la app se cierra y vuelve en la versión nueva |
| Error | Un `InlineMessage` de error con el motivo (por ejemplo, que no existe la carpeta) y **Reintentar** |

El orden lo arma `UpdateCoordinator`: descarga, anota cómo corría el bot (`BotRunModes.Detect`), lo detiene con
`ServiceControlPlanner` como **Detener**, aplica con `ApplyUpdatesAndRestart` y, al abrir la versión nueva,
`ResumeAfterUpdateAsync` lo vuelve a arrancar igual (`ServiceControlPlanner.PlanResume`). `VelopackApp.Build()` es lo
primero de `Program.Main`: atiende los argumentos con que Velopack abre la app al instalar, actualizar y desinstalar
(`OnBeforeUninstallFastCallback` quita la tarea `IAConector-app` si corre esta instalación) y no aplica nada solo al
arrancar (`SetAutoApplyOnStartup(false)`). El bot (`iaconector.exe`) no lo necesita: Velopack solo llama al ejecutable
principal. Si la carpeta del programa es la de datos, la de configuración, la del log o la del candado, o si una
contiene a la otra en cualquier sentido (por un `--installto` mal elegido), la tarjeta lo avisa en rojo («Tus datos
están dentro del programa»; `InstallLayout.FoldersAtRisk`).

## Cómo habla con el bot

```
IAConector.Desktop ──► canal local (tubería con nombre o socket Unix) ──► bot corriendo
        │
        ├──► config.json de usuario (configuración guiada, como iaconector setup)
        └──► arranque automático o proceso del bot (iniciar, reiniciar, detener, como iaconector restart y stop)
```

- **Estado y personas** van por el [canal local de administración](ARCHITECTURE.md#canal-local-de-administración), con
  `LocalControlClient`: cada pedido abre una conexión, la usa y la cierra. Si el bot no responde en 2 segundos, la app
  lo muestra como apagado. Los errores del canal llegan en español tal como los arma el bot (PIN incorrecto, pausa,
  sesión vencida, owner protegido).
- **Dónde busca al bot.** Lee la configuración igual que los subcomandos de la terminal (`ClientConfiguration`): un
  `appsettings.json` junto al ejecutable si existe, tu `config.json` de usuario y las variables de entorno. De ahí salen
  la base (`Database:Path`), el canal (`LocalControl:Endpoint`), el log y el candado, así que encuentra el mismo canal
  que abrió el bot.
- **Iniciar, reiniciar y detener** usan `BotServiceControl` y `ServiceControlPlanner`, lo mismo que
  `iaconector restart` y `stop`: **Detener** termina primero al supervisor, para que no vuelva a levantar el bot. El
  interruptor de arranque automático usa `AutostartPlanner`, lo mismo que `iaconector autostart`. Para iniciar el bot
  sin arranque automático (y para activarlo) busca `iaconector` junto a la app, en el `PATH` o en la carpeta de
  instalación.

## Probar contra un bot de prueba

Nunca la conectes a tu bot de verdad mientras pruebas. Levanta uno aparte con todo en una carpeta temporal y Telegram y
herdr apagados, y abre la app con las mismas variables:

```powershell
$t = Join-Path $env:TEMP "iaconector-prueba"
$env:IACONECTOR_CONFIG = "$t\config.json"
$env:IACONECTOR_LOG = "$t\logs\iaconector.log"
$env:Database__Path = "$t\data\iaconector.db"
$env:Bot__InstanceLockPath = "$t\iaconector.lock"
$env:LocalControl__Endpoint = "iaconector-admin-prueba"
$env:Telegram__Enabled = "false"
$env:Herdr__Enabled = "false"
dotnet run --project IAConector.Worker      # en una terminal
dotnet run --project IAConector.Desktop     # en otra, con las mismas variables
```

**Detener** e **Iniciar** actúan sobre el bot que indica `Bot:InstanceLockPath`: con estas variables, sobre el de
prueba. Lo mismo `iaconector stop` con las mismas variables, que es la forma segura de apagarlo al terminar. Con un
candado en otra carpeta, `stop`, `restart`, **Detener** e **Iniciar** solo terminan o lanzan los procesos de ese bot
(y su supervisor, si tiene): no tocan la tarea `IAConector-app`, el agente de launchd ni la unidad de systemd, que son
uno por usuario y manejan el bot de la carpeta por defecto. La app guarda su propio estado (el candado de instancia
única, `iaconector-desktop.wake` para traer al frente la ventana abierta, sus preferencias de apariencia y, al
actualizar, cómo corría el bot en `iaconector-desktop.update.json`) en la carpeta de ese candado, así que con estas
variables tampoco toca la de tu bot real y puede abrirse junto a la app que ya usas. Para revisar que responde sin
abrir la ventana: `iaconector admin estado` con las mismas variables.

## Si corres el bot desde el código

Si corres el bot con `dotnet run --project IAConector.Worker` (el perfil `worker` pone `DOTNET_ENVIRONMENT=Development`)
y guardas el token, los dueños o el grupo en `IAConector.Worker/appsettings.Development.json`, la app no ve esos valores y
lo que guarda el asistente no les gana. Esto sale de leer el código, no de una prueba con tus archivos.

**Qué lee cada uno.** El bot y la app arman la configuración en el mismo orden, de menor a mayor prioridad:
`appsettings.json`, tu `config.json`, `appsettings.{entorno}.json` y las variables de entorno (`BotHostBuilder.Create`,
`ClientConfiguration.Load` y `UserConfigFile.AddTo`, que mete `config.json` justo después de `appsettings.json`). Cambia la
carpeta de donde salen los `appsettings` (`AppContentRoot.Resolve`): la carpeta actual si tiene `IAConector.Worker.csproj`;
si no, la del ejecutable si tiene `appsettings.json`; si no, la actual si tiene algún `appsettings*.json`; si no, la del
ejecutable.

- El bot con `dotnet run --project IAConector.Worker` lee los `appsettings*.json` de su carpeta `bin`, donde la compilación
  los copia, o los de `IAConector.Worker` si lo corres desde esa carpeta, en `Development`.
- La app con `dotnet run --project IAConector.Desktop`, desde la raíz del repo o desde su carpeta, no encuentra ningún
  `appsettings`: esas carpetas no los tienen y el proyecto no los copia. Lee solo tu `config.json` y las variables de
  entorno.

**Qué muestra la app** si todo está en `appsettings.Development.json` y `config.json` no existe o está vacío:

- Abre el asistente en el primer paso («Conecta tus sesiones de Claude Code con Telegram»). El panel decide que falta
  todo con `config.json` y las variables (`BotSettingsReader`), y el asistente elige el paso solo con `config.json`
  (`SetupProgressStore`).
- Si sales del asistente, Inicio dice «Te faltan el bot, tu usuario como dueño, el grupo con temas y la carpeta de
  trabajo», y Configuración
  muestra «Sin bot», «Nadie vinculado como dueño», «Sin grupo» y «Sin carpeta».
- Busca la base, el candado y el canal en las rutas por defecto. Si `appsettings.Development.json` cambia `Database:Path`,
  `Bot:InstanceLockPath` o `LocalControl:Endpoint`, no encuentra tu bot de desarrollo y lo muestra detenido. Si no los
  cambia, esas rutas son las del bot instalado: la app ve y maneja ese, el de verdad.

**Si completas el asistente ahí:**

- La app escribe el token, la carpeta de trabajo, las sesiones con escritura y el asistente central en el `config.json` de `IACONECTOR_CONFIG` o, sin esa variable, en el de tu usuario
  (`%APPDATA%\IAConector\config.json` en Windows; las otras rutas en [APP-SETTINGS.md](APP-SETTINGS.md#archivos)). Es el
  mismo archivo que usa el bot instalado. El dueño y el grupo los escribe el bot que atendió la vinculación, en el
  `config.json` que resuelve él con sus propias variables.
- «Encendiendo tu bot» y «Guardar y reiniciar el bot» terminan el proceso que tiene el candado y arrancan el arranque
  automático si está instalado o, si no, el `iaconector` que esté junto a la app, en el `PATH` o en la carpeta de
  instalación (`ServiceControlPlanner.Plan`, `BotExecutable.Find`). Nunca vuelven a lanzar tu `dotnet run`.
- Tu bot en `Development` no deja que `config.json` le gane a `appsettings.Development.json`: cada clave definida en ese
  archivo conserva su valor y `config.json` solo aporta las que faltan (la prueba
  `User_file_overrides_appsettings_but_not_the_environment_file` lo fija). Las listas se combinan por posición: si los dos
  archivos tienen `ChatAccess:Owners`, cada campo del dueño 0 de `appsettings.Development.json` reemplaza al del dueño 0
  que guardó el asistente, y solo sobreviven los dueños de posiciones que ese archivo no tiene. No se cambian estas
  reglas: el archivo de entorno siempre manda.

**Cómo hacerlo sin riesgo:**

1. No abras la app con la configuración por defecto mientras corres el bot desde el código. Apunta los dos al mismo bot
   de prueba con las variables de [Probar contra un bot de prueba](#probar-contra-un-bot-de-prueba), incluida
   `IACONECTOR_CONFIG`.
2. Para probar el asistente completo con Telegram, usa un bot de Telegram de prueba, no apagues Telegram y corre el bot
   en un entorno que no tenga archivo propio (`$env:DOTNET_ENVIRONMENT = "Prueba"`), o saca de
   `appsettings.Development.json` lo que llena el asistente: `Telegram:Enabled`, `BotToken`, `BotUsername`, `Mode` y
   `ForumChatId`; `ChatAccess:Owners`; `Herdr:Enabled`, `AllowedRootPath`, `WritableMode`, `WritableSessionNames`,
   `ExecutablePath` y `Controller`.
3. Si solo quieres ver en la app lo que usa tu bot de desarrollo, ábrela desde `IAConector.Worker` con el mismo entorno:
   `cd IAConector.Worker; $env:DOTNET_ENVIRONMENT = "Development"; dotnet run --project ..\IAConector.Desktop`. Así
   lee los mismos `appsettings` y encuentra el mismo canal. No la uses para configurar: lo que guarda va a `config.json`,
   que pierde contra `appsettings.Development.json`, y los pasos del asistente siguen mirando solo `config.json`.
4. Reinicia el bot tú, con `Ctrl+C` y `dotnet run`. «Iniciar», «Reiniciar» y «Detener» de la app actúan sobre el bot del
   candado, y los dos primeros arrancan otro ejecutable.

## Para quien la programa

**Avalonia** es un framework de interfaz para .NET que dibuja la misma ventana en Windows, macOS y Linux. Las vistas se
escriben en XAML (`.axaml`), un XML que describe los controles, y Avalonia las dibuja con Skia. El tema base es *Fluent*,
con acento índigo y la capa visual propia de `Theme/` encima; sigue el modo claro u oscuro del sistema salvo que elijas
uno (ver [Tema y controles](#tema-y-controles)).

**MVVM** (Model-View-ViewModel) separa la vista de la lógica: la vista (`StatusView.axaml`) solo declara controles y
*bindings*, y el ViewModel (`StatusViewModel`) tiene el estado y los comandos en C# puro, sin saber de ventanas. Por eso
los ViewModels se prueban sin abrir ninguna ventana.

**CommunityToolkit.Mvvm** genera el código repetitivo de MVVM al compilar: `[ObservableProperty]` sobre una propiedad
parcial crea el aviso de cambio que la vista escucha, y `[RelayCommand]` sobre un método crea el comando que usa un
botón, con su `CanExecute`.

**Bindings compilados.** Cada vista declara `x:DataType` con su ViewModel y el proyecto tiene
`AvaloniaUseCompiledBindingsByDefault`: un binding a una propiedad que no existe es un error de compilación, no una
falla silenciosa al correr.

Organización:

| Carpeta | Qué contiene |
|---------|--------------|
| `Program.cs`, `App.axaml` | Entrada: instancia única, arranque de Avalonia, tema y qué vista corresponde a cada ViewModel |
| `Features/Shell` | Ventana principal, riel de navegación (`NavRail`) con sus tres anchos, título, versión, las capas de diálogos y avisos, y el cambio entre asistente y panel. El asistente entra por `IOnboardingFlow` (`Open(OnboardingRequest)` y el evento `Closed`): `OnboardingRequest.Resume` retoma, `Again` empieza de cero y una `OnboardingSection` abre solo ese tramo |
| `Theme` | La capa visual: tokens de color, espacio y forma (`Tokens.axaml`), íconos (`Icons.axaml`), tipografía, botones, campos, tarjetas y el `ControlTheme` de cada control propio (`Theme/Controls`) |
| `Controls` | Controles reutilizables sin lógica de negocio (ver [Tema y controles](#tema-y-controles)) |
| `Assets` | Marca de la app: SVG maestro (`iaconector.svg` y su versión de 16 px), `.ico` de 16 a 256 px y PNG de 512 y 1024 |
| `Features/Status`, `People`, `Pin`, `Settings`, `Setup` | Una carpeta por pantalla: vista y ViewModel juntos |
| `Features/Onboarding` | El asistente: `OnboardingViewModel` decide el paso inicial con lo que ya tiene `config.json`, navega y consulta las vinculaciones; un ViewModel y una vista por paso (`WelcomeStep`, `BotStep`, `StartBotStep`, `OwnerStep`, `GroupStep`, `WorkspaceStep`, `ProtectStep`, `DoneStep`). `BeginShortFlowAsync` abre un solo paso (bot, dueño, grupo o espacio) para cambiarlo desde otra pantalla |
| `Services` | Lo que toca el mundo, detrás de interfaces: canal con el bot (`IBotChannel`), iniciar y detener (`IBotServiceController`), instalar herdr y Claude Code con tu permiso (`ToolInstaller.cs`: `ToolInstallPlans` e `IToolInstallRunner`), configuración guiada (`IUserSetupService`), lo que ya está configurado y guardar el espacio de trabajo o el chat privado (`ISetupProgressStore`), dónde está cada cosa (`IBotEnvironment`), qué parte de la configuración existe para el panel (`IBotSettingsReader`), abrir y copiar enlaces (`ILinkLauncher`), abrir archivos, temporizadores, la sesión de PIN en memoria, confirmaciones (`IDialogService`), avisos breves (`IToastService`) y la apariencia elegida, tema y movimiento (`IAppearanceService`). `DesktopServices.AddDesktop` es la raíz de composición |
| `Services/Updates` | Las actualizaciones con Velopack: `UpdateCoordinator` (el orden: descargar, detener el bot, aplicar y retomar), `VelopackAppUpdater` (Velopack detrás de `IAppUpdater`), `UpdateFeed` (la carpeta de `Updates:Source`), `UpdateResumeStore` (cómo corría el bot antes de actualizar), `InstallLayout` (carpetas del programa y cuáles no puede tocar) y `UninstallCleanup` (quitar la tarea al desinstalar) |

### Tema y controles

Ningún color, tamaño de letra ni espacio va escrito en una vista: todo sale de `Theme/Tokens.axaml`, que define cada
token dos veces, una para el tema claro y otra para el oscuro (`ThemeDictionaries`). Se usan con `DynamicResource`
para que cambiar de tema no exija reabrir la ventana.

| Grupo | Tokens |
|-------|--------|
| Superficies | `CanvasBrush` (fondo de la ventana), `SurfaceBrush` (tarjetas), `SurfaceAltBrush` (riel, panel de pasos), `SurfaceHoverBrush`, `SurfacePressedBrush`, `DividerBrush`, `ControlBorderBrush`, `BorderStrongBrush` |
| Texto | `TextPrimaryBrush`, `TextSecondaryBrush`, `TextTertiaryBrush`, `TextDisabledBrush` |
| Acento | `AccentBrush`, `AccentHoverBrush`, `AccentPressedBrush`, `OnAccentBrush`, `AccentTextBrush`, `AccentSubtleBrush`, `AccentSubtleTextBrush`, `AccentColor` |
| Estados | `SuccessBrush`/`SuccessBgBrush`, `WarningBrush`/`WarningBgBrush`, `DangerBrush`/`DangerBgBrush`, `DangerHoverBrush`, `OnDangerBrush` |
| Otros | `QrInkBrush` y `QrPaperBrush` (el QR siempre es negro sobre blanco), `ScrimBrush`, `CardShadow`, `OverlayShadow`, `BrandBrush` |
| Espacio y forma | `Space4` a `Space48`, `PagePaddingWide`/`Medium`/`Compact`, `CardPadding`, `ReadingMaxWidth` (880), `WizardContentMaxWidth` (640), `ControlCornerRadius` (4), `OverlayCornerRadius` (8), `PillCornerRadius`, `MonoFontFamily` |

Las clases de texto son `Display`, `Title`, `Subtitle`, `BodyLarge`, `Body`, `BodyStrong`, `Caption`, `Mono`,
`FieldLabel` y `FieldHelp` (más `Secondary`, `Tertiary`, `AccentText`, `Success` y `Danger` para el color). Los
botones usan `primary`, `danger`, `subtle`, `icon`, `link` y `small`; un ícono delante del texto se pone con
`c:ButtonAssist.Icon="{StaticResource Icon.X}"` (y `c:ButtonAssist.IconAfter="True"` para ponerlo detrás). Las
tarjetas sueltas son `Border.Card`. `TextBox.invalid` marca un campo con error.

Una prueba (`TokenContrastTests`) lee `Tokens.axaml` y exige contraste WCAG de 4.5:1 para cada par de texto y 3:1 para
bordes, íconos y estados, en los dos temas. Si cambias un color y la prueba falla, el color no sirve.

Controles de `Controls/` (espacio de nombres `IAConector.Desktop.Controls`, prefijo `c:` en las vistas):

| Control | Para qué |
|---------|----------|
| `Card` | Tarjeta con `Header`, `Description`, `Icon` y `HeaderActions` |
| `StatusPill` | Estado con ícono y texto (`Kind`: Neutral, Ok, Warning, Error, Info, Busy); nunca solo color |
| `InlineMessage` | Mensaje en la página (`Severity`, `Title`, `Message`, `ActionText`/`ActionCommand`, `Actions`, `IsClosable`); reemplaza al texto rojo suelto |
| `ConfirmDialog` y `DialogHost` | Confirmación modal dentro de la ventana; se pide con `IDialogService.ConfirmAsync(new ConfirmRequest(...))` |
| `Toast` y `ToastHost` | Aviso breve abajo a la derecha que se va solo a los 4 s; se pide con `IToastService.Show(texto)` |
| `ProgressRing` | Indicador de carga (`IsActive`) |
| `EmptyState` | Lista vacía con ícono, título, texto y una acción |
| `KeyValueRow` | Dato técnico con etiqueta; `IsMono`, `CanCopy` y `OpenCommand` |
| `SecretBox` | Token o llave oculta, con mostrar/ocultar, «Pegar» y validación |
| `FolderField` | Ruta con «Elegir carpeta…» y validación |
| `ChecklistItem` | Ítem de verificación (`State`: Pending, Active, Done, Optional, Warning, Error) |
| `AdaptivePanel` | Dos columnas lado a lado (la primera a su ancho) que se apilan bajo `SideBySideMinWidth`; la usan el QR y sus instrucciones |
| `QrCode` y `QrCard` | QR vectorial con módulos alineados al píxel; la tarjeta suma enlace, copiar, abrir, cuenta regresiva y estados vencido y listo |
| `Stepper` | Pasos (`StepperStep`) en vertical o como «Paso n de N» con barra |
| `NavRail` | Navegación lateral con íconos y contador (`Badge`); `IsCompact` la deja en íconos y `ShowsCompactLabels` suma el nombre debajo |
| `PersonRow` | Fila de persona con iniciales, nombre, píldoras (`Pills`), detalle (`Meta`) y acciones (`Actions`) |
| `SettingRow` | Fila de configuración con `Label`, `Value`, `Hint` y una acción (`ActionText`/`ActionCommand`) o un control propio como contenido |
| `SegmentedFilter` | Filtro de opciones con contador (`SegmentedFilterItem`); la opción elegida lleva además una barra de acento, que tiene contraste de 3:1 |
| `WizardFrame` | Marco del asistente: barra superior, panel de pasos, cuerpo y pie con Atrás y la acción principal. Anima la entrada de cada paso (`StepTransitionDuration`, `StepTransitionOffset`) y hace la acción principal con `Enter` solo después de que `UserInteraction` vio un clic o una tecla completa que no sea `Enter` en esa ventana |
| `Motion` | `Motion.Reduce`, propiedad heredada que la ventana toma de **Reducir el movimiento** y apaga las animaciones |
| `PageTitle` | La clase `PageTitle` marca el título de nivel 1 de una página o paso (enfocable, fuera del orden de tabulación); `PageTitle.FocusIn` le pasa el foco |
| `AppMark` y `AppLogo` | La marca: burbuja índigo con `›`, simplificada bajo 24 px |

El tema que eliges (sistema, claro u oscuro) y **Reducir el movimiento** son preferencias de esta app y no del bot: se
guardan en `iaconector-desktop.preferences.json` (`theme` y `reduce_motion`), junto al candado de instancia única de la
app, y no en `config.json`. Avalonia 12 no expone la preferencia del sistema de reducir el movimiento
(`IPlatformSettings` solo da tamaños de toque, teclas y colores), por eso es un ajuste de la app.

Para ver todos los controles en los dos temas, corre las pruebas de `ControlsRenderingTests`,
`ScreensRenderingTests`, `AutostartRenderingTests`, `InstallerRenderingTests`, `OnboardingHeadlessTests` y
`DesktopShellHeadlessTests` con la variable `IACONECTOR_CAPTURES` apuntando a una carpeta:
guardan ahí las capturas (galería de controles, marco del asistente, cada paso del asistente y cada pantalla del panel en
640x480, 1024x700 y 1280x800, algunas al 150 % de escala en `escala-150` y un paso a mitad de su entrada en
`transicion`). Las capturas se toman con el movimiento reducido para que no salgan a mitad de una animación:

```powershell
$env:IACONECTOR_CAPTURES = "$env:TEMP\capturas"
dotnet test IAConector.Tests --filter "FullyQualifiedName~RenderingTests|FullyQualifiedName~OnboardingHeadless|FullyQualifiedName~DesktopShellHeadless"
```

Reglas de dependencias en [ARCHITECTURE.md](ARCHITECTURE.md#capas). Las pruebas están en `IAConector.Tests/Desktop`
(ver [UNIT-TESTING.md](UNIT-TESTING.md)).

## Licencias

Todo lo que agrega la app es gratis para uso comercial:

| Paquete | Versión | Licencia |
|---------|---------|----------|
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter | 12.1.2 | MIT |
| Dependencias de Avalonia (Avalonia.Skia, Avalonia.HarfBuzz, Avalonia.Win32, Avalonia.X11, Avalonia.Native, Avalonia.FreeDesktop, Avalonia.FreeDesktop.AtSpi, Avalonia.Remote.Protocol) | 12.1.2 | MIT |
| Avalonia.BuildServices | 11.3.2 | MIT |
| Avalonia.Angle.Windows.Natives | 2.1.27548.20260419 | BSD-3-Clause (ANGLE) |
| SkiaSharp y sus nativos | 3.119.4 | MIT |
| HarfBuzzSharp y sus nativos | 8.3.1.3 | MIT |
| MicroCom.Runtime | 0.11.6 | MIT |
| Tmds.DBus.Protocol | 0.94.1 | MIT |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| Velopack (instalación y actualizaciones; sin dependencias en net10.0) | 1.2.161 | MIT |
| vpk (herramienta local para armar el instalador; no va en la app) | 1.2.161 | MIT |
| QRCoder (también en `iaconector vincular`) | 1.6.0 | MIT |
| Microsoft.Extensions.DependencyInjection | 10.0.1 | MIT |
| Avalonia.Headless (solo en las pruebas) | 12.1.2 | MIT |
| Íconos de Fluent UI System Icons (solo los trazos, copiados en `Theme/Icons.axaml`) | `main` del repositorio, diciembre de 2026 | MIT, Copyright (c) 2020 Microsoft Corporation |

El instalador lleva los binarios de Velopack (`Setup.exe`, `Update.exe` y el acceso), que salen del mismo proyecto MIT.
Para armarlo, `vpk` usa además herramientas propias que no van en el paquete: `zstd.exe` para los deltas (BSD-3, con
licencia doble GPL-2.0 a elección), y no usamos las que traen licencias distintas (WiX, MS-RL, solo con `--msi`;
`signtool`, solo para firmar).

La fuente Inter que trae `Avalonia.Fonts.Inter` se distribuye con la SIL Open Font License 1.1. No se usan los
complementos de pago de Avalonia (Accelerate, DiagnosticsSupport).

Los íconos son los trazos de [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) en 20 px,
copiados como `Geometry`; no se agrega ningún paquete. Su licencia MIT pide conservar el aviso de copyright, que va en
la tabla de arriba.

QRCoder calcula los módulos de los códigos QR: en la app los dibuja el control `QrCode` como vector, alineado al píxel, y
en la terminal se muestran con caracteres.
Se fija en 1.6.0 porque es la última versión cuyo paquete para .NET 6 o superior no depende de nada; desde 1.7.0 ese
mismo grupo trae `System.Drawing.Common`, que fuera de Windows no funciona y la app no necesita.
