# Instalación y configuración

La forma corta: consigues el paquete de tu sistema, corres el instalador y le hablas al bot. No necesitas .NET ni
configurar una base de datos (es un archivo local que IAConector crea solo). Hoy no hay versiones en la [página de
Releases](https://github.com/erickh224/IAConector/releases): el paquete se arma en local con `scripts/publish.ps1` o
`scripts/publish.sh` ([Armar los paquetes](#armar-los-paquetes)) y el instalador de Windows con
`scripts\package\package-windows.ps1` ([Armar el instalador](#armar-el-instalador)). Releases llegará cuando se
publique el primer tag `v*`. Más abajo está la [instalación manual desde el
código](#instalación-manual-desde-el-código), para desarrollar o ajustar todo a mano.

**Antes de empezar**, ten instalados [herdr](https://herdr.dev) y Claude Code (con la sesión iniciada en `claude`), y
una cuenta de Telegram. La configuración guiada de la app de escritorio te ofrece instalarlos, en Windows y también
en macOS y Linux (ver [herdr y Claude Code](#herdr-y-claude-code-instalados-con-tu-permiso)).

## Windows con instalador (app de escritorio y actualizaciones)

Es la forma recomendada en Windows: un `Setup.exe` que instala la app de escritorio y el bot juntos, crea los accesos y
se actualiza desde una carpeta. Lo arma [Velopack](https://velopack.io) (MIT). Por ahora no se publica en Releases: lo
armas tú con el script de abajo y lo copias al otro PC.

### Armar el instalador

Desde la raíz del repo, con el SDK de .NET 10:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package\package-windows.ps1 -Version 1.4.0
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package\package-windows.ps1 -Version 1.4.1 -Output "$env:USERPROFILE\IAConector-actualizaciones"
```

El script publica `iaconector-desktop.exe` (la app, el ejecutable principal) e `iaconector.exe` (el bot) para
`win-x64`, autocontenidos y de un solo archivo, en la misma carpeta, con la carpeta `runtimes\win-x64` del bot
(whisper.cpp, para las notas de voz) y `appsettings.json` (la plantilla, sin credenciales; nunca copia los appsettings
de tu carpeta del proyecto). Después corre `vpk pack`, la herramienta de
Velopack fijada en `.config/dotnet-tools.json` (versión 1.2.161; la instala `dotnet tool restore`). Sin `-Version`
usa `1.0.0-dev.<fecha>`. Deja en `-Output` (por defecto `dist\velopack`, que no va al repo):

| Archivo | Qué es | Tamaño (1.0.0) |
|---------|--------|---------------|
| `IAConectorApp-win-Setup.exe` | El instalador que abre la persona | ~114 MB |
| `IAConectorApp-<versión>-full.nupkg` | El paquete completo de esa versión | ~107 MB |
| `IAConectorApp-<versión>-delta.nupkg` | Solo los cambios desde la versión anterior que ya estaba en `-Output` | depende del cambio (~2,3 MB entre dos compilaciones casi iguales) |
| `IAConectorApp-win-Portable.zip` | La misma app sin instalar: la descomprimes donde quieras, no crea accesos ni entrada para desinstalar y se actualiza igual desde la carpeta | ~107 MB |
| `releases.win.json`, `RELEASES`, `assets.win.json` | El índice que leen las actualizaciones | < 1 KB |

Arma cada versión nueva en la misma carpeta de salida: `vpk` usa las anteriores para el delta, y esa carpeta es la
carpeta de actualizaciones.

### Qué instala y dónde

`Setup.exe` no pide administrador. Instala para tu usuario en `%LOCALAPPDATA%\IAConectorApp`:

```
%LOCALAPPDATA%\IAConectorApp
├── IAConector Desktop.exe      acceso que abre current\iaconector-desktop.exe
├── Update.exe                  el actualizador de Velopack
├── packages\                   los paquetes que guarda Velopack
└── current\                    se reemplaza entera en cada actualización
    ├── iaconector-desktop.exe  la app
    ├── iaconector.exe          el bot (y la terminal: status, stop, autostart…)
    ├── runtimes\win-x64\       whisper.cpp, para transcribir las notas de voz
    ├── appsettings.json        la plantilla; no la edites, se reemplaza al actualizar
    └── sq.version
```

Crea los accesos «IAConector Desktop» en el escritorio y en el menú Inicio, y la entrada para desinstalar en
Configuración de Windows → Aplicaciones. Al terminar abre la app, que te lleva por la configuración guiada.

**Tus datos quedan afuera, a propósito.** El identificador del paquete es `IAConectorApp`, no `IAConector`: así la
carpeta del programa queda al lado de tus datos y no los contiene.

| Qué | Dónde | ¿Lo toca el instalador? |
|-----|-------|-------------------------|
| Programa | `%LOCALAPPDATA%\IAConectorApp` | Sí: lo instala, lo reemplaza al actualizar y lo borra al desinstalar |
| Base, PIN, log, candados, offset de Telegram, inbox, preferencias de la app | `%LOCALAPPDATA%\IAConector` | No |
| Configuración (`config.json`, con el token) | `%APPDATA%\IAConector` | No |
| Carpeta de actualizaciones | `%USERPROFILE%\IAConector-actualizaciones` (o la que configures) | No: solo la lee |

La prueba `InstallLayoutTests` fija que la carpeta del programa nunca es igual ni contiene la de datos, la de
configuración ni la del log, y que el script usa el mismo identificador. `Setup.exe --installto <carpeta>` instala en
otra carpeta: no elijas `%LOCALAPPDATA%\IAConector`, ni una que la contenga, ni una que esté dentro de ella. Si la
carpeta ya tiene archivos, `Setup.exe` pregunta si la sobrescribe y, si aceptas, la vacía al instalar; desinstalar
también la vacía. Si igual queda así, Configuración → Actualizaciones lo avisa en rojo.

El instalador no agrega `iaconector` al PATH. Para usar la terminal, llama al bot por su ruta
(`& "$env:LOCALAPPDATA\IAConectorApp\current\iaconector.exe" status`) o instala además el paquete `.zip` (ver
[cómo conviven](#el-instalador-y-el-paquete-zip-juntos)).

**Arranque automático.** El interruptor de la app (o `iaconector autostart on`, corrido desde `current\`) registra la
tarea `IAConector-app` con la ruta `...\IAConectorApp\current\iaconector.exe`. Esa ruta no lleva la versión, así que
la tarea sigue sirviendo después de cada actualización (lo fija la prueba
`Autostart_registered_from_the_installed_app_points_to_the_stable_current_folder`).

### SmartScreen

El instalador no está firmado (la firma de código es de pago y por ahora no la usamos). Al abrir `Setup.exe` desde una
descarga, Windows muestra «Windows protegió su PC» de Microsoft Defender SmartScreen con «Editor: desconocido». Toca
**Más información** y después **Ejecutar de todas formas**. Pasa una vez por archivo descargado; las actualizaciones no
lo muestran, porque las aplica `Update.exe`, que ya está instalado. Si lo copias por una carpeta de red o un USB, puede
no aparecer. Comprueba el archivo antes con `Get-FileHash IAConectorApp-win-Setup.exe` contra el hash que te pase quien
lo armó.

### Actualizaciones

La app busca versiones nuevas en una carpeta, sin internet ni GitHub:

| Clave | Por defecto |
|-------|-------------|
| `Updates:Source` en tu `config.json` (o la variable `Updates__Source`) | `%USERPROFILE%\IAConector-actualizaciones` |

```json
{ "Updates": { "Source": "D:\\releases\\iaconector" } }
```

Acepta `%VARIABLES%` y `~\`. Copia ahí lo que deja el script (o arma con `-Output` apuntando a ella). En
**Configuración → Actualizaciones** ves la versión instalada, la carpeta y el botón **Buscar actualizaciones**. Si hay
una versión nueva, **Actualizar y reiniciar**:

1. Descarga el paquete (delta si puede) con el avance en pantalla, con el bot todavía corriendo.
2. Anota cómo estaba corriendo el bot (arranque automático, supervisor suelto, bot solo o detenido) en
   `%LOCALAPPDATA%\IAConector\iaconector-desktop.update.json`.
3. Lo detiene con el mismo plan que **Detener** (`iaconector stop`): primero el supervisor y, con arranque automático,
   la tarea queda en pausa para que no lo levante a mitad de la actualización. Nunca termina procesos por nombre. Si no
   lo puede detener, no actualiza nada y lo dice.
4. Velopack cierra la app, termina lo que siga corriendo desde la carpeta del programa (por ruta, no por nombre),
   reemplaza `current\` y la vuelve a abrir en la versión nueva.
5. La app nueva lee la nota y arranca el bot igual que antes: reactiva y corre la tarea, o lanza el supervisor o el bot
   en segundo plano. Si estaba detenido, lo deja detenido. Si Velopack no puede ni empezar a aplicar, la app sigue
   abierta, lo dice y vuelve a arrancar el bot en el momento. Si falla después de que la app se cerró, el bot vuelve a
   arrancar la próxima vez que abras la app; hasta entonces, con arranque automático, la tarea queda en pausa.

Una copia que no viene del paquete de Velopack (por ejemplo `dotnet run`) muestra «Sin instalador» y no busca
actualizaciones. Inicio → «Detalles técnicos» muestra la versión instalada.

### Desinstalar

Desde Configuración de Windows → Aplicaciones → «IAConector Desktop» → Desinstalar. Velopack primero termina lo que
corre desde la carpeta del programa (la app y, si salen de `current\`, el bot y su supervisor). Después le avisa a la
app, que en menos de 20 s quita la tarea `IAConector-app` si corre el `iaconector.exe` de esta instalación (una tarea
del paquete `.zip` no se toca), y solo entonces borra la carpeta.

- **Quita:** `%LOCALAPPDATA%\IAConectorApp` entera, los accesos y la entrada de Aplicaciones.
- **Conserva:** `%LOCALAPPDATA%\IAConector` (base, PIN, logs, inbox), `%APPDATA%\IAConector\config.json`, la carpeta de
  actualizaciones, herdr y Claude Code. Si reinstalas, el bot sigue con tus personas, temas y configuración. Para
  borrar todo, elimina esas dos carpetas a mano después.

### herdr y Claude Code, instalados con tu permiso

En el primer paso de la configuración guiada de la app («Conecta tus sesiones de Claude Code con Telegram»), la
tarjeta «Herramientas en este PC» revisa si `herdr` y `claude` están en el PATH. A la que falte le ofrece
**Instalar…**, que no instala nada todavía: muestra el comando exacto que va a correr, con «Copiar el comando» y el
enlace a las instrucciones oficiales. Solo **Instalar ahora** lo ejecuta, con tu usuario y sin administrador, y
**Cancelar** no corre nada. En Windows corre con PowerShell; en macOS y Linux, con `/bin/sh -c`. Si no termina en 10
minutos, la app lo detiene. Al terminar vuelve a revisar (en Windows, antes relee el PATH de tu usuario y del sistema):
dice si quedó instalado o, si no lo encuentra, que abras una terminal nueva o sigas las instrucciones oficiales.

| Herramienta | Comando que corre (Windows) | macOS y Linux | Fuente |
|-------------|-----------------------------|---------------|--------|
| Claude Code | `powershell -NoProfile -ExecutionPolicy Bypass -Command "irm https://claude.ai/install.ps1 \| iex"` | `curl -fsSL https://claude.ai/install.sh \| bash` | [code.claude.com/docs/en/setup](https://code.claude.com/docs/en/setup) |
| herdr | `powershell -ExecutionPolicy Bypass -c "irm https://herdr.dev/install.ps1 \| iex"` | `curl -fsSL https://herdr.dev/install.sh \| sh` | [herdr.dev/tui/docs/install](https://herdr.dev/tui/docs/install/) y [herdr.dev/agent-guide.md](https://herdr.dev/agent-guide.md) |

Son los instaladores oficiales de cada uno: descargan el programa de internet. Claude Code además necesita que inicies
sesión una vez con `claude` en una terminal. Si tu antivirus bloquea el de herdr, su documentación propone el de
`cmd` (`curl.exe -fsSLo install.cmd https://herdr.dev/install.cmd && install.cmd && del install.cmd`), que la app no
corre: hazlo tú.

### El instalador y el paquete .zip juntos

Son dos formas de instalar lo mismo y conviene usar una. El instalador trae la app y el bot y se actualiza solo; el
`.zip` con `install.ps1` trae solo el bot de terminal, lo deja en `%LOCALAPPDATA%\Programs\IAConector` con
`iaconector` en el PATH y se actualiza corriendo el instalador nuevo. Comparten datos y configuración. Si tienes los
dos, la app usa siempre el `iaconector.exe` que viene con ella, y la tarea `IAConector-app` (una sola por usuario) corre
el del último que activó el arranque automático. Ojo con dos casos:

- Reinstalar el `.zip` sin `-Autostart` actualiza la tarea `IAConector-app` solo si corre el `iaconector.exe` del
  `.zip`; si la había activado la app, la deja como está. Con `-Autostart` la pasa al `.zip` y lo avisa: desde ahí la
  app ya no arranca sola hasta que vuelvas a activar su interruptor.
- `uninstall.ps1` del `.zip` borra la tarea `IAConector-app` solo si corre el `iaconector.exe` del `.zip`: si la había
  activado la app, la deja. Si la tarea quedó apuntando al `.zip` (caso anterior), desinstalarlo la borra: vuelve a
  activarla con el interruptor de la app.

## Windows con el paquete .zip (solo terminal)

1. **Consigue** `iaconector-win-x64.zip` (ver [Armar los paquetes](#armar-los-paquetes)) y descomprímelo: deja una
   carpeta `iaconector-win-x64`.
2. **Instala**: en esa carpeta abre PowerShell y corre

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
   ```

3. **Habla con el bot**: responde las preguntas de la configuración guiada; al terminar, abre una terminal nueva, corre
   `iaconector` y escribe `/ayuda` en el tema General de tu grupo.

## macOS

1. **Consigue** `iaconector-osx-arm64.tar.gz` (Apple Silicon) o `iaconector-osx-x64.tar.gz` (Intel) y descomprímelo:
   `tar -xzf iaconector-osx-arm64.tar.gz`.
2. **Instala**: `sh iaconector-osx-arm64/install.sh`
3. **Habla con el bot**: responde las preguntas; al terminar corre `iaconector` y escribe `/ayuda` en el tema General.

## Linux

1. **Consigue** `iaconector-linux-x64.tar.gz` (o `iaconector-linux-arm64.tar.gz`) y descomprímelo:
   `tar -xzf iaconector-linux-x64.tar.gz`.
2. **Instala**: `sh iaconector-linux-x64/install.sh`
3. **Habla con el bot**: responde las preguntas; al terminar corre `iaconector` y escribe `/ayuda` en el tema General.

Junto a los paquetes queda `SHA256SUMS`: para comprobar la descarga, `sha256sum -c SHA256SUMS --ignore-missing` (Linux),
`shasum -a 256 -c SHA256SUMS --ignore-missing` (macOS) o `Get-FileHash iaconector-win-x64.zip` (Windows, y compara con
la línea de ese archivo).

## Qué hace el instalador

- Copia el programa, con su carpeta `runtimes` (las bibliotecas de whisper.cpp para las notas de voz), a una carpeta de
  tu usuario (sin administrador ni `sudo`) y crea el comando `iaconector`:

  | | Programa | Comando |
  |---|---|---|
  | Windows | `%LOCALAPPDATA%\Programs\IAConector` | `iaconector`, en el PATH de tu usuario |
  | macOS | `~/Library/Application Support/IAConector/app` | `~/.local/bin/iaconector` |
  | Linux | `${XDG_DATA_HOME:-~/.local/share}/IAConector/app` | `~/.local/bin/iaconector` |

  Si `~/.local/bin` no está en tu PATH, el instalador te dice qué línea agregar a tu `~/.zshrc` o `~/.bashrc`. En macOS
  le quita la cuarentena al programa y a las bibliotecas de whisper.cpp y los firma localmente, para que el sistema los
  deje correr.
- Corre `iaconector setup`, la configuración guiada (`-NoSetup` / `--no-setup` se la salta).
- No instala nada que arranque solo, salvo que lo pidas (ver [Arranque automático](#arranque-automático-opcional)); lo
  puedes activar después con `iaconector autostart on`.

`-WhatIf` (Windows) o `--dry-run` (macOS y Linux) muestran lo que haría sin cambiar nada. Para otra carpeta:
`-InstallPath <carpeta>` en Windows; `--app-dir <carpeta>` (programa) y `--bin-dir <carpeta>` (comando) en macOS y
Linux. `sh install.sh -h` lista las opciones.

## Notas de voz: el primer arranque

El bot transcribe en tu PC las notas de voz que mandas al tema de una sesión (ver `Voice` en
[APP-SETTINGS.md](APP-SETTINGS.md)). Para eso necesita el modelo de Whisper, que no viene en el paquete:

- **Al primer arranque lo baja solo**, en segundo plano y una sola vez: `ggml-small.bin`, ~466 MB, a `models` dentro de
  la carpeta local de IAConector (`%LOCALAPPDATA%\IAConector\models` en Windows). Pide ~670 MB libres (el modelo y un
  margen) y el log muestra el avance cada 10 %. Mientras baja, las notas de voz llegan a la sesión como audio, igual
  que antes, y el bot te dice que todavía está bajando el modelo. Si se corta, no queda nada a medias: lo vuelve a
  intentar con la próxima nota de voz, pasados 10 minutos, o al reiniciar el bot.
- **Sin internet o sin espacio**, copia tú el archivo a esa carpeta o indica otro con `Voice:ModelPath`. Para no bajarlo
  nunca, `Voice:Enabled: false`.
- **Lo que necesita el equipo**: en Windows, el [Visual C++ Redistributable](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)
  de 64 bits (2015-2022; suele estar, porque lo traen muchos programas); Whisper.net declara Windows 11 o Windows
  Server 2022 como mínimo. En Linux, `libstdc++6`, `libgomp1` y glibc 2.31 o más nueva. En x64 la CPU debe tener AVX,
  AVX2 y FMA. Si falta algo, la nota de voz llega como audio y el log dice qué no pudo cargar.
- **Cuánto tarda**: en un Intel Core Ultra 7 155H, una nota de 6 segundos tarda unos 7 a 9 segundos con `small` (el
  modelo procesa el audio en bloques de 30 s, así que una nota corta cuesta casi lo mismo que una de 30 s). `base` o
  `tiny` son más rápidos y se equivocan más.

## La configuración guiada (`iaconector setup`)

1. Revisa que `herdr` y `claude` estén en el PATH y guarda la ruta completa de herdr, para que el bot lo encuentre
   aunque arranque solo (launchd, systemd y el Programador de tareas no siempre ven el PATH de tu terminal).
2. Te pide el **token del bot**: en Telegram abre **@BotFather**, envía `/newbot` y copia el token. Lo valida con
   Telegram antes de seguir.
3. Te pide crear un **grupo con temas**: crea un grupo, agrega al bot, activa **Temas** en la configuración del grupo,
   haz al bot administrador con el permiso **Gestionar temas** y escribe cualquier mensaje en el grupo. De ese mensaje
   saca tu id de usuario (quedas como owner) y el del grupo. Si prefieres solo el chat privado, escríbele directo al bot.
   Sin escribir ids ni mensajes de prueba: [Vincular con Telegram](#vincular-con-telegram-con-códigos-qr).
4. Te pregunta la **carpeta de trabajo**: el bot solo ve y abre sesiones de herdr dentro de ella.
5. Te pregunta **a qué sesiones puede escribir** el bot (mandarles mensajes, pararlas, cambiarles el modo): ninguna por
   ahora, todas (`*`) o los nombres de pestaña que indiques. Mirarlas siempre puede. Si repites el setup, Enter mantiene
   las que ya tenías y `-` las quita todas.
6. Te pregunta el **nombre de tu asistente central** (por ejemplo Hermes; `controlador` por defecto): una pestaña de
   herdr con Claude Code que el bot mantiene siempre abierta en tu carpeta de trabajo, con su tema en Telegram, para
   pedirle lo que no tiene comando. También te responde en tu chat privado con el bot: lo que le escribas ahí, y no sea
   comando, le llega a ella (`Herdr:Controller:AnswerPrivateChat`, `true` por defecto). `-` lo deja apagado.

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

## Vincular con Telegram (con códigos QR)

Es la otra forma de configurar lo de Telegram, sin escribir ningún id: escaneas códigos con el teléfono y el bot se
entera solo de quién eres y cuál es tu grupo. Está en la configuración guiada de la [app de escritorio](DESKTOP.md)
(se abre sola mientras falte algo; en Configuración, «Continuar la configuración guiada» o «Repetir la configuración
guiada») y en la terminal (`iaconector vincular`, solo dueño y grupo). La configuración guiada de arriba sigue igual,
y en la app queda como «Configuración manual».

Dos palabras que conviene tener claras:

- Un **deep link** es un enlace de Telegram que abre el bot con un dato adentro. `https://t.me/TuBot?start=<código>`
  abre el chat privado con el bot y, cuando tocas **Iniciar**, el bot recibe `/start <código>`.
  `https://t.me/TuBot?startgroup=<código>&admin=manage_topics+delete_messages` te deja elegir un grupo, agrega el bot y
  le propone ser administrador con esos dos permisos; el bot recibe el mismo código en el grupo. Es el mecanismo que
  documenta Telegram ([deep linking](https://core.telegram.org/bots/features#deep-linking),
  [enlaces con permisos de administrador](https://core.telegram.org/api/links#bot-links)).
- Un **código QR** es ese mismo enlace dibujado como un cuadrado de puntos: la cámara del teléfono lo lee y abre
  Telegram. Si estás en el mismo equipo donde usas Telegram, usa «Copiar enlace» o ábrelo directo.

El código del enlace es un valor al azar que sirve **una sola vez** y vence a los **10 minutos**. El bot lo guarda solo
en memoria (si se reinicia, el código deja de servir) y nunca lo escribe en el log. Un enlace usado, vencido o falso
recibe en Telegram una respuesta neutra («Este enlace no es válido o ya venció…») y no cambia nada. Si un código llega
a un chat que no le corresponde (el de dueño escrito en un grupo, donde otros lo pueden ver, o el del grupo en un
privado), el bot lo anula y tienes que generar otro.

### Paso a paso en la app

La app abre el asistente sola mientras falte algo, y si sales a la mitad retoma en el primer paso pendiente.

1. **Conecta tus sesiones de Claude Code con Telegram.** Lo que necesitas y, en «Herramientas en este PC», si herdr y
   Claude Code están instalados; si falta alguno, lo avisa, te ofrece instalarlo y puedes seguir.
2. **Tu bot.** La app muestra un QR que abre **@BotFather** en el teléfono (o el botón «Abrir @BotFather»). Envíale
   `/newbot`, elige un nombre y un @usuario que termine en `bot`, y pega aquí el token que te responde (se escribe
   oculto). La app lo valida con Telegram (`getMe`). Si ya tenías un bot guardado, «Seguir con @tubot» se salta el
   token.
3. **Encendiendo tu bot.** Guarda el token en tu `config.json`, inicia o reinicia el bot y espera a que responda. Si
   falla, lo dice y ofrece «Reintentar».
4. **Tú como dueño.** Aparece un QR: escanéalo, toca **Iniciar** en el chat con el bot y la app muestra que quedaste
   como dueño. El bot te guarda en `ChatAccess:Owners` y te da la bienvenida en el chat.
5. **El grupo con temas.** En una instalación nueva, antes del QR te pide crear el PIN de administración («Primero,
   protege la administración»), porque ya tienes dueño. Después, otro QR: elige un grupo (o crea uno nuevo) y acepta
   que el bot sea administrador. La lista de la app se va marcando: bot agregado, **Temas** activados (si faltan,
   actívalos en Telegram: nombre del grupo → Editar → Temas, y la app lo detecta sola en unos segundos), permiso
   **Gestionar temas** y, opcional, **Eliminar mensajes**. Cuando todo está bien, guarda el grupo en
   `Telegram:ForumChatId` con el modo Forum. En «¿No puedes escanear?» puedes detectar el grupo con un mensaje (la
   configuración manual) o seguir solo con el chat privado.
6. **Tu espacio.** La carpeta de trabajo y el nombre de tu asistente central; en «Opciones avanzadas», las sesiones a
   las que el bot puede escribir.
7. **Protege la administración.** Solo aparece si todavía no hay PIN: puedes crearlo aquí u omitirlo.
8. **Listo.** Un resumen con «Cambiar» en cada fila; «Guardar y reiniciar el bot» cierra el proceso.

Los códigos duran 10 minutos: la app muestra cuánto les queda y, si vencen, «Generar otro». Ir atrás o salir cancela
el código pendiente.

**Por qué se reinicia.** El bot lee `config.json` al arrancar. Al vincularte quedas como owner en la base de inmediato
(ya puedes escribirle por privado), pero los avisos a owners y el modo Forum con el grupo nuevo se aplican cuando el bot
vuelve a arrancar. La app lo reinicia en el último paso y `iaconector vincular` al terminar.

**Quién puede vincular.** Si hay un PIN de administración, vincular lo pide (abre una sesión, igual que «Personas»).
Si no hay PIN y el bot arrancó sin owners, es la primera instalación: puedes vincularte como dueño sin PIN, porque el
canal local ya es solo de tu usuario del PC, que de todos modos puede editar `config.json`. En cuanto hay un dueño (en
la configuración o recién vinculado), empezar otra vinculación sin PIN se niega y te pide crear el PIN primero, para
que nadie más que use el PC con tu sesión se agregue como dueño o cambie el grupo. Por eso, en una instalación nueva,
la app te pide crear el PIN al pasar al grupo. `iaconector vincular` sin nada vincula al dueño y, al pedir el código
del grupo, termina con el código de salida 5 y reinicia el bot para que use al dueño nuevo: crea el PIN con
`iaconector admin pin` y sigue con `iaconector vincular grupo`.

### Desde la terminal

```sh
iaconector vincular          # tú como dueño y después el grupo
iaconector vincular dueño    # solo el dueño
iaconector vincular grupo    # solo el grupo
```

Con el bot corriendo, muestra el QR dibujado con caracteres, el enlace y la hora en que vence, y va escribiendo lo que
pasa («Vinculado: …», «le faltan los temas…»); pregunta al bot cada 2 s. Si hay PIN, lo pide. Ctrl+C cancela el
código. Al terminar, si cambió la configuración, reinicia el bot. Usa los mismos códigos de salida que
`iaconector admin`.

## Arranque automático (opcional)

Para que el bot quede corriendo en segundo plano, arranque al iniciar sesión y vuelva solo si se cae, actívalo con
`iaconector autostart on`, con `-Autostart` (Windows) o `--autostart` (macOS y Linux) en el instalador, o con el
interruptor «Encender solo y volver a levantarlo si se cae» de la [app de escritorio](DESKTOP.md#arranque-automático).
Los tres hacen lo mismo: el instalador y la app llaman al mismo código que `iaconector autostart on`.

| Sistema | Cómo queda | Si el bot se cae |
|---------|-----------|------------------|
| Windows | Tarea programada `IAConector-app` de tu usuario, que corre `iaconector run --supervised` sin ventana: al iniciar sesión, al desbloquear, al despertar y cada 15 min si no está corriendo | El supervisor lo vuelve a levantar en 5 s; la tarea de cada 15 min queda de respaldo |
| macOS | Agente de launchd `com.iaconector.agent` (`~/Library/LaunchAgents`), con `KeepAlive` | launchd lo relanza (como mucho cada 30 s) |
| Linux | Unidad `iaconector.service` de `systemd --user`, con `Restart=always` | systemd lo relanza a los 30 s |

```sh
iaconector autostart on        # lo activa (o actualiza la definición si ya estaba) y lo arranca
iaconector autostart off       # lo quita; el bot que esté corriendo sigue corriendo, pero ya no vuelve solo
iaconector autostart status    # activado, en pausa o apagado, y si hay un supervisor corriendo
```

`on` y `off` aceptan `--dry-run`: muestran cada paso y la definición completa (el XML de la tarea, el `.plist` o la
unidad) sin cambiar nada. `on` registra la ruta del `iaconector` que lo corre, así que úsalo desde el programa instalado.
En Windows `off` borra la tarea y termina solo al supervisor; en macOS y Linux, launchd y systemd detienen el bot al
quitarlo, y `off` lo vuelve a lanzar en segundo plano si estaba corriendo.

El arranque automático es uno solo por usuario y maneja el bot del candado por defecto. Lo decide
`Bot:InstanceLockPath`, no la carpeta de datos: si apunta a otro candado (un bot de prueba), `on` y `off` no hacen nada
y lo explican, y `stop` y
`restart` manejan ese bot solo por sus procesos, sin tocar la tarea, el agente ni la unidad.

Es la única forma de arranque automático: si tenías la tarea `IAConector` de una versión anterior (la que corría
`scripts\supervisor.ps1`), el instalador con `-Autostart` la quita, solo si su acción menciona `supervisor.ps1`. Si tu
tarea `IAConector-app` es de antes del supervisor (corre el bot directo y tarda hasta 15 min en volver),
`iaconector autostart status` lo avisa y `iaconector autostart on` la actualiza.

En Linux, para que siga corriendo sin una sesión abierta: `loginctl enable-linger $USER`.

### El supervisor (`iaconector run --supervised`)

Es el mismo ejecutable en otro modo: no atiende Telegram, solo arranca el bot como proceso hijo (con los mismos
argumentos, sin `--supervised`, y el mismo entorno) y lo vuelve a arrancar cuando termina. Lo usa la tarea de Windows;
en macOS y Linux no hace falta, porque launchd y systemd ya relanzan el bot, pero puedes correrlo a mano en cualquier
sistema. Anota cada arranque y cada salida, con su código, en el log de siempre.

- **Cuándo lo vuelve a arrancar.** A los 5 s si el bot alcanzó a correr 60 s o más. Si se cae antes de 60 s, la espera
  se duplica cada vez (10 s, 20 s, 40 s…) hasta 5 min, y vuelve a 5 s tras una corrida de más de 60 s.
- **Si ya hay otro bot.** Si el candado del bot (`Bot:InstanceLockPath`) está tomado, por ejemplo porque lo abriste a
  mano, el supervisor no lanza nada: queda en espera, lo revisa cada 60 s y arranca el bot cuando el candado se libera.
  Si el hijo sale con el código 3 (otra instancia), también espera 60 s.
- **Si la configuración no sirve.** El bot sale con el código 78 cuando la configuración no es válida (por ejemplo,
  `Telegram:UsePolling: false` sin `Telegram:WebhookSecretToken`, o un `config.json` que no es JSON). Eso no se arregla
  solo: el supervisor lo reintenta cada 5 min y el log dice qué corregir. Si el supervisor tampoco puede leer la
  configuración para saber qué candado usar (un `config.json` que no es JSON, o un valor de `Bot` con el tipo
  equivocado), lo anota en el log y sale con el código 78, sin arrancar el bot, y la tarea lo vuelve a intentar en su
  siguiente disparo.
- **Uno por carpeta de datos.** El supervisor toma su propio candado, `iaconector-supervisor.lock`, junto al del bot (y
  deja su PID en `iaconector-supervisor.pid`). Un segundo supervisor para la misma carpeta sale con el código 3.
- **Si matan al supervisor.** El bot sigue corriendo, sin supervisión (en Windows corre en su propia consola oculta,
  así que tampoco cae con la consola del supervisor). La tarea lanza un supervisor nuevo en el siguiente disparo de
  15 min, o al minuto si el Programador de tareas cuenta esa salida como una falla (`RestartOnFailure`, no lo
  probamos); ese supervisor encuentra el candado tomado y espera hasta que el bot termine para tomar el relevo. Si el
  bot se cuelga sin terminar, el supervisor no lo detecta.
- `Ctrl+C` lo detiene a él y al bot. En Windows el bot corre en su propia consola oculta: sus mensajes van al log, no a
  la terminal del supervisor.

| Código de salida del bot | Qué significa | Qué hace el supervisor |
|---|---|---|
| 0 u otro | Terminó o se cayó | Lo vuelve a arrancar con la espera de arriba |
| 3 | Otra instancia tiene el candado | Espera y revisa cada 60 s |
| 78 | La configuración no es válida | Lo reintenta cada 5 min |

### Estado, reinicio y detención

```sh
iaconector status     # versión, si corre (y su PID), el supervisor, el arranque automático, la configuración y el final del log
iaconector restart    # lo reinicia con el mismo gestor (tarea, launchd o systemd); sin arranque automático, lo lanza en segundo plano
iaconector stop       # lo detiene de verdad: primero el supervisor, después el bot; en Windows además pausa la tarea
iaconector --version  # la versión instalada
```

`restart` y `stop` aceptan `--dry-run`: muestran lo que harían sin hacerlo. `stop` termina primero al supervisor, para
que no vuelva a levantar el bot, y después al bot. Sin arranque automático, `restart` vuelve a lanzar el supervisor si
había uno, o el bot solo si no.

**En pausa.** En Windows, `stop` desactiva la tarea para que no lo vuelva a levantar: el arranque automático queda
instalado pero en pausa, y vuelve con `iaconector restart` (o «Iniciar» en la app), que la reactiva. En macOS y Linux
el bot detenido queda en pausa hasta `iaconector restart` o hasta que vuelvas a iniciar sesión (launchd y systemd
cargan el agente). `iaconector autostart status`, `iaconector status` y la app muestran «en pausa».
`/version` en el tema General (o el final de `/ayuda`) dice qué versión está corriendo.

## Log

El bot escribe su log en un archivo que rota solo: al llegar a 5 MB empieza `iaconector_001.log`, `iaconector_002.log`
y así, y guarda los 5 más nuevos. Lo hace igual si lo arrancas a mano, desde el IDE o con el arranque automático:

| Sistema | Carpeta |
|---------|---------|
| Windows | `%LOCALAPPDATA%\IAConector\logs` |
| macOS | `~/Library/Application Support/IAConector/logs` |
| Linux | `${XDG_DATA_HOME:-~/.local/share}/IAConector/logs` |

`iaconector status` muestra las últimas líneas. Para seguirlo en vivo: `Get-Content
"$env:LOCALAPPDATA\IAConector\logs\iaconector.log" -Tail 50 -Wait` (Windows) o `tail -f
"${XDG_DATA_HOME:-$HOME/.local/share}/IAConector/logs/iaconector.log"` (Linux). Si rotó, el más nuevo es el de número
más alto. La variable de entorno `IACONECTOR_LOG` cambia la ruta del archivo (acepta `%VARIABLES%`). El log nunca trae
el token del bot, pero sí ids y textos de los chats: en macOS y Linux su carpeta queda solo para tu usuario. Los
`iaconector-app.log` y `iaconector.log.1` que dejaban las versiones anteriores se pueden borrar.

## Avisos desde la terminal (`iaconector notify`)

Para que un script o una tarea larga te avise por Telegram, con el bot corriendo o no:

```sh
iaconector notify general "Terminó el respaldo"
iaconector notify Soportes "Deploy listo en dev"
make test 2>&1 | tail -n 20 | iaconector notify "Generic · Soportes" -
```

Escribe en el grupo con temas (`Telegram:ForumChatId`) con el token de tu configuración. El tema se elige por su
nombre: `general` es el tema General; si no, el nombre exacto, la pestaña sola (lo que va después de « · ») o una parte
que calce con un solo tema, sin distinguir mayúsculas ni tildes. Si calza con varios o con ninguno, no envía nada y
lista los temas abiertos. Solo usa los temas que el bot ya creó (los lee de su base, sin modificarla); no crea temas.
Con `-` (o sin texto y con una tubería) lee el texto de la entrada estándar. Sale con 0 si lo envió, 1 si Telegram o
el tema fallaron y 2 si falta configuración o el texto.

## Administrar el acceso desde el PC

Además de `/acceso` en Telegram, puedes ver el estado del bot y decidir quién entra desde una terminal del mismo PC,
con el bot corriendo. La [app de escritorio](DESKTOP.md) hace lo mismo con ventanas, por el mismo canal.

```sh
iaconector admin estado                    # cómo está el bot; no pide PIN
iaconector admin pin                       # crea el PIN la primera vez; después lo cambia
iaconector admin pendientes                # solicitudes sin aprobar
iaconector admin personas                  # todas las personas, con un id corto
iaconector admin aprobar 1a2b3c4d          # aprueba como lector
iaconector admin aprobar @anap operador    # aprueba como operador
iaconector admin rol 5005 lector           # cambia el rol de alguien activo
iaconector admin bloquear 1a2b3c4d         # el bot lo ignora sin avisarle
iaconector admin desbloquear 1a2b3c4d      # vuelve a su rol, o a pendiente si nunca se aprobó
```

A la persona la nombras con el id corto que muestra la lista, con su id del canal (por ejemplo el número de Telegram) o
con su @usuario. Las reglas son las mismas de `/acceso`: los owners de `ChatAccess:Owners` se ven pero no se tocan, y
solo se dan los roles lector y operador. Cada cambio queda en el log como «local admin», y los owners reciben en su
chat privado de Telegram un aviso corto («🖥️ Desde el PC: Ana ahora es lector»). Si apruebas a alguien de Telegram,
el bot le avisa que ya tiene acceso, igual que con los botones.

**El PIN.** Todo lo que no es `estado` pide un PIN de 4 a 12 dígitos, que se escribe sin que se vea en pantalla. Hasta
que lo crees con `iaconector admin pin`, esas operaciones se niegan. El bot no guarda el PIN: guarda una huella
(**PBKDF2-SHA256**: el PIN se mezcla con un valor al azar, la *sal*, y se pasa 600 000 veces por SHA-256, así que
probar PIN uno por uno es lento aunque alguien copie el archivo). La huella va en `admin-pin.json`, junto a la base, en
un archivo que solo tu usuario puede leer. Con el PIN correcto, el bot abre una sesión que dura 15 minutos sin uso
(`LocalControl:SessionIdleMinutes`) y como máximo 8 horas; cada comando de la terminal abre la suya y la cierra al
terminar. Tras 5 PIN incorrectos seguidos hay que esperar 1 minuto, y cada pausa siguiente dura el doble (2, 4, 8
minutos…, hasta 24 horas); la cuenta sobrevive a un reinicio y un PIN correcto la pone en cero. Cambiar el PIN cierra
todas las sesiones abiertas con el anterior.

**Si olvidas el PIN.** En una terminal con tu usuario del PC, con el bot corriendo o detenido:

```sh
iaconector admin pin --reset
```

Borra `admin-pin.json`, con lo que se cierran todas las sesiones abiertas, y lo anota en `admin-audit.log`, en la misma
carpeta. Después creas uno nuevo con `iaconector admin pin`. Que baste con tu usuario del PC es a propósito: el PIN
protege la administración de quien se siente frente al PC con tu sesión abierta, no de un programa que ya corre como
tú (ese podría leer la base o el archivo igual). Para eso está la cuenta del sistema operativo.

**Códigos de salida**: 0 listo (o sin cambios), 1 la operación no se pudo (persona no encontrada, owner, estado que no
corresponde), 2 uso incorrecto, 4 el bot no responde y 5 problema con el PIN (sin crear, incorrecto, en pausa o sesión
vencida).

`iaconector admin` habla con el bot por un **canal local**: en Windows una *tubería con nombre* (named pipe, un buzón
del sistema que solo existe dentro del PC y que aquí solo tu usuario puede abrir), y en macOS y Linux un *socket Unix*
(un archivo especial, `control/admin.sock` en la carpeta de la base, con permisos solo para ti). Ninguno es un puerto
de red: nadie de afuera puede conectarse. Cómo funciona y por qué no es HTTP: [ARCHITECTURE.md](ARCHITECTURE.md#canal-local-de-administración).

## Actualizar

Con el instalador de Windows: **Configuración → Actualizaciones** (ver [Actualizaciones](#actualizaciones)).

Con el paquete `.zip` o `.tar.gz`: arma o consigue el paquete nuevo (hoy no hay versiones en Releases) y corre el
instalador otra vez. Reemplaza el programa, conserva tu configuración y vuelve a correr la configuración guiada (salvo
con `-NoSetup` / `--no-setup`). `iaconector --version` confirma la versión instalada.

- **Windows:** detiene el bot que corre desde la carpeta del programa, haya o no arranque automático. Si la tarea
  `IAConector-app` existe y corre el `iaconector.exe` de esa carpeta, la vuelve a registrar y arranca el bot con la
  versión nueva; si no existe o corre otra instalación (la app), el bot queda detenido hasta que corras `iaconector`.
- **macOS y Linux:** reemplaza el programa sin detener el bot. Con arranque automático lo reinicia con la versión
  nueva; sin él, el bot que corría sigue con la versión vieja hasta que lo reinicies.

## Desinstalar

Con el instalador de Windows: Configuración de Windows → Aplicaciones (ver [Desinstalar](#desinstalar) arriba).

Con el paquete `.zip` o `.tar.gz`:

| Sistema | Comando |
|---------|---------|
| Windows | `powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\IAConector\uninstall.ps1"` |
| macOS | `sh ~/Library/Application\ Support/IAConector/app/uninstall.sh` |
| Linux | `sh "${XDG_DATA_HOME:-$HOME/.local/share}/IAConector/app/uninstall.sh"` |

Quita el arranque automático, el comando, el PATH y la carpeta del programa. Tu configuración se conserva; con
`-RemoveConfig` / `--remove-config` también se borra. En Windows, `uninstall.ps1` borra la tarea `IAConector-app` solo
si corre el `iaconector.exe` de esa carpeta: si la había activado la app de escritorio, la deja y lo avisa.

## Armar los paquetes

`.github/workflows/release.yml` arma los paquetes de cada versión cuando se sube un tag `vX.Y.Z` (o `vX.Y.Z-rc.1`,
que queda como prerelease): corre las pruebas, publica los cinco paquetes con esa versión y `SHA256SUMS`, y crea el
release. Todavía no se ha subido ningún tag `v*`, así que hoy no hay releases: los paquetes se arman a mano, como
sigue. `.github/workflows/ci.yml` compila y corre las pruebas en cada push y pull request.

Para armarlos a mano, desde la raíz del repo y con el SDK de .NET 10:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1                                # todos
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Runtime win-x64 -Version 1.4.0
```

```sh
sh scripts/publish.sh                                  # todos, en macOS o Linux
sh scripts/publish.sh osx-arm64 --dist /tmp/dist --version 1.4.0
```

Deja en `dist/` un `iaconector-<runtime>.zip` (Windows) o `.tar.gz` (macOS y Linux) por runtime: `win-x64`,
`osx-arm64`, `osx-x64`, `linux-x64` y `linux-arm64`, más `SHA256SUMS`. Cada uno trae un ejecutable autocontenido de un
solo archivo (~50 MB comprimido, sin necesidad de .NET en el equipo de destino), la carpeta `runtimes/<sistema>-<arquitectura>`
con las bibliotecas de whisper.cpp de ese runtime (~2 MB, para las notas de voz; va suelta junto al ejecutable porque
Whisper.net no las encuentra dentro del archivo único), `appsettings.json` (la plantilla, sin credenciales), el instalador, el desinstalador, un README, `config.example.json` y `VERSION`. Nunca copia los
appsettings de tu carpeta del proyecto. Desde Windows el `.tar.gz` sale sin permisos de ejecución: el instalador se los
pone. `-Version` / `--version` queda en el ejecutable (lo muestran `iaconector --version`, `/version` y el log al
arrancar); sin él, la versión es la del proyecto con la fecha.

El instalador de Windows con la app de escritorio y actualizaciones se arma aparte, con
`scripts\package\package-windows.ps1` (ver [Armar el instalador](#armar-el-instalador)); por ahora no lo arma
GitHub Actions.

Para probar un cambio en tu equipo, `-Install` / `--install` arma solo el paquete de tu sistema y corre su instalador
(sin la configuración guiada): reemplaza el programa instalado y, si tenías arranque automático, reinicia el bot con
la versión nueva.

---

# Instalación manual desde el código

Para desarrollar o dejarlo corriendo desde el repo: bot de Telegram, grupo con temas, permisos y appsettings.
Ningún paso necesita subir credenciales al repo.

## 1. Requisitos

| Herramienta | Para qué | ¿Obligatoria? |
|-------------|----------|---------------|
| .NET 10 SDK | Compilar y correr el bot | Sí |
| Cuenta de Telegram | Crear el bot y usarlo | Sí |
| herdr | Las sesiones de agentes que el bot muestra y maneja | Sí, para las sesiones |
| Claude Code CLI con sesión iniciada | El agente que corre en cada sesión de herdr | Sí, para las sesiones |
| Visual C++ Redistributable x64 (Windows) | whisper.cpp, que transcribe las notas de voz ([Notas de voz](#notas-de-voz-el-primer-arranque)) | No: sin él, las notas de voz llegan como audio |

## 2. Base de datos

No hay que instalar nada. Todo (accesos, temas, cola de mensajes) vive en un archivo SQLite que el bot
crea al primer arranque y actualiza sola en cada versión nueva (migraciones automáticas). Por defecto está en la
carpeta de datos del usuario:

| Sistema | Archivo |
|---------|---------|
| Windows | `%LOCALAPPDATA%\IAConector\iaconector.db` |
| macOS | `~/Library/Application Support/IAConector/iaconector.db` |
| Linux | `~/.local/share/IAConector/iaconector.db` |

Para guardarlo en otro lado, usa `Database:Path` (una ruta relativa se toma desde esa misma carpeta). Al arrancar,
el log dice qué archivo abrió. Junto a él aparecen `iaconector.db-wal` e `iaconector.db-shm`: son parte de la base
mientras el bot corre, no los borres. En macOS y Linux, la base nueva queda legible solo
para tu usuario.

**Respaldo:** con el bot detenido, copia los tres archivos (o solo `iaconector.db` si los otros dos ya no están).

**Retención:** cada hora se borran los trabajos terminados de la cola y las delegaciones a herdr terminadas de más de
`Retention:Days` días (7 por defecto), y las solicitudes de acceso pendientes de más de 30 días. `0` apaga esa
limpieza, pero no la que va aparte y siempre corre: las delegaciones terminadas se borran al día de terminar y las
marcas de transcript (hasta dónde se reenvió cada sesión) que no cambian hace 7 días, se borran cada 6 horas. Nunca se
borra lo que el bot necesita para funcionar: personas aprobadas, identidades, grupos, temas de sesiones ni
delegaciones en curso.

**Al actualizar desde una versión anterior al recorte de diciembre de 2026**, la base borra sola las tablas del
asistente retirado (historial de conversaciones, modo agente, conectores MCP y auditoría de tools). Personas, roles,
temas y la cola quedan igual.

## 3. Crear el bot de Telegram

1. En Telegram abre **@BotFather** y envía `/newbot`.
2. Elige un nombre visible y un usuario que termine en `bot` (por ejemplo `MiConectorBot`).
3. BotFather te entrega el **token** (`123456789:AA...`). Guárdalo: va en `Telegram:BotToken` y no se comparte.
4. Opcional, en BotFather:
   - `/setjoingroups` → **Enable**, si vas a usar el modo Forum.
   - No hace falta `/setcommands`: el bot publica su menú de comandos al arrancar (en todos los chats y en el
     grupo de temas; ahí solo los que responde dentro de un tema, para no tapar los de Claude Code como `/mcp`).

### Tu id de usuario

El bot autoriza por `from.id` numérico, nunca por @usuario. Para saber el tuyo:

- Corre `dotnet run --project IAConector.Worker -- setup` (la configuración guiada lo detecta, junto con el id del grupo,
  y lo guarda en tu config.json de usuario), o
- escríbele a **@userinfobot**, o
- con el bot **apagado**, envíale un mensaje a tu bot y abre
  `https://api.telegram.org/bot<TOKEN>/getUpdates`; el número está en `message.from.id`.

> Mientras el bot corre en modo polling, `getUpdates` desde el navegador falla con 409: detén el bot antes.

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

   Como administrador, el bot recibe todos los mensajes del grupo; no hace falta tocar el modo privacidad.
4. Obtén el **chat_id del grupo**: con el bot apagado, escribe algo en el grupo y abre `getUpdates` como en el
   paso 3. El id está en `message.chat.id` y **empieza con `-100`**.
5. Quién puede escribir en el grupo: los owners de `ChatAccess` más los ids que pongas en
   `Telegram:ForumAllowedUserIds`. Estar en esa lista no da acceso: quien no es owner queda pendiente hasta que lo
   apruebes, como en el privado. A quien no es owner ni está en la lista, el bot lo ignora en el grupo sin avisarle. El
   grupo se autoriza por su chat_id; no hace falta agregarlo a `ChatAccess:Conversations`.

## 5. Configuración (appsettings)

`IAConector.Worker/appsettings.template.json` trae las claves principales sin credenciales; las demás tienen su valor
por defecto en el código ([APP-SETTINGS.md](APP-SETTINGS.md)). `Updates:Source` no va en la plantilla a propósito: es
de cada PC y va en tu `config.json`. Cópialo:

```powershell
cd IAConector.Worker
Copy-Item appsettings.template.json appsettings.Development.json   # para correr en tu PC
Copy-Item appsettings.template.json appsettings.Production.json    # solo si vas a desplegar
```

Esos archivos están en `.gitignore`: quedan en tu máquina y **no se suben**.

> Si venías de la versión en que el proyecto se llamaba `IAConector.Api`, mueve tus `appsettings.*.json` de esa carpeta
> a `IAConector.Worker`. El programa instalado no cambia.

Además, el bot lee tu archivo de configuración de usuario, el que escribe la configuración guiada
(`%APPDATA%\IAConector\config.json` en Windows; ver [La configuración guiada](#la-configuración-guiada-iaconector-setup)).
Va justo después de `appsettings.json`: pisa sus valores, pero `appsettings.<Entorno>.json`, las variables de entorno
y la línea de comandos lo pisan a él. Con `dotnet run --project IAConector.Worker` lee los appsettings de esa carpeta; el
programa instalado, los de su propia carpeta, aunque lo lances desde otra.

### Mínimo para que funcione

| Clave | Valor |
|-------|-------|
| `Telegram:Enabled` | `true` |
| `Telegram:BotToken` | El token de BotFather |
| `Telegram:BotUsername` | El usuario del bot, sin `@` |
| `ChatAccess:Owners` | Tú, como primer administrador (ver abajo) |
| `Herdr:Enabled` | `true` (la plantilla trae `false`) |
| `Herdr:AllowedRootPath` | Tu carpeta de trabajo (la plantilla la trae vacía). Vacía, el bot no lista ninguna sesión, `/nuevo` no abre sesiones y la sesión controlador no arranca |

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

Los temas se llaman `<workspace> · <pestaña>` y se ajustan solos si cambias nombres en herdr. Si creas un tema a mano,
el bot no hace nada con lo que escribas ahí: te ofrece abrir ahí una sesión (con `Herdr:AllowCreateSessions`) o vincularle una
pestaña que no tenga tema, y desde ese momento el tema toma ese mismo formato de nombre.

### Opcionales

Las sesiones de herdr están apagadas en el template (`Herdr:Enabled: false`); la configuración guiada las prende.

| Sección | Para qué |
|---------|----------|
| `Herdr` | `Enabled: true` para `/sesiones`, `/leer`, `/modo`, escribirle a una sesión desde su tema y los avisos de actividad. `AllowedRootPath` limita las carpetas. Por defecto (`WritableMode: Names` con la lista vacía) el bot solo mira las sesiones: para escribirles, pon sus nombres en `WritableSessionNames` o usa `WritableMode: All`, que vale solo para agentes Claude. La sesión controlador siempre se puede escribir, y las que abre el bot con `/nuevo` también, hasta que el bot se reinicie |

Detalle de cada clave: [APP-SETTINGS.md](APP-SETTINGS.md).

## 6. Primer arranque

```powershell
dotnet build IAConector.sln
dotnet test IAConector.sln
dotnet run --project IAConector.Worker --launch-profile worker
```

En el log debe aparecer:

- `Telegram polling iniciado desde el offset …`
- con Forum: `Telegram en modo Forum: grupo de temas -100...`

Corre **una sola instancia**: al arrancar, el bot toma un candado (`iaconector.lock` en `%LOCALAPPDATA%\IAConector`;
en macOS, `~/Library/Application Support/IAConector`; en Linux, `~/.local/share/IAConector`). Si ya hay otra
corriendo, la nueva escribe `Ya hay otra instancia de IAConector corriendo (PID …)` y sale con **código 3** sin
arrancar nada. Para ver cuál es: `iaconector status` o `tasklist | findstr /i iaconector`. El candado lo suelta
Windows cuando el proceso termina, aunque muera de golpe, así que no hay que borrar nada a mano (en macOS y Linux,
igual).

## 7. Dejarlo corriendo desde el repo

El arranque automático es uno solo, el del instalador. Para dejar corriendo tu versión del código, arma el paquete de
tu sistema e instálalo con arranque automático:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Install -Autostart
```

```sh
sh scripts/publish.sh --install --autostart
```

Después de cada cambio basta `publish.ps1 -Install` / `publish.sh --install` (sin `-Autostart`): reemplaza el programa
y reinicia el bot con la versión nueva.
Lee la misma configuración de usuario (`iaconector setup`) que el código que corres con `dotnet run`; el
`appsettings.Development.json` del repo solo lo usa `dotnet run`.

Las versiones anteriores traían `scripts\install-autostart.ps1` y `scripts\supervisor.ps1`, con la tarea `IAConector`
que corría `dotnet run` o la versión publicada en `%LOCALAPPDATA%\IAConector\app`. Ya no existen: el instalador con
`-Autostart` quita esa tarea y su supervisor, solo si la acción de la tarea menciona `supervisor.ps1`. La carpeta
`%LOCALAPPDATA%\IAConector\app` (y `app.old`, `app.next`) que dejaba `publish.ps1` se puede borrar; tus datos
(`iaconector.db`, `logs`) quedan en `%LOCALAPPDATA%\IAConector`.

### Correr desde el IDE con el bot instalado

Si el bot instalado está corriendo, el que lances desde Visual Studio o `dotnet run` sale con código 3. Detenlo con
`iaconector stop` antes de depurar y vuelve con `iaconector restart`. `Bot:SingleInstance: false` apaga el candado,
pero dos procesos con el mismo token de Telegram se pisan (409); úsalo solo con otro bot o sin Telegram. Para dos bots
distintos en el mismo PC, dale a cada uno:

- su propio `Bot:InstanceLockPath` (una ruta relativa se toma desde `%LOCALAPPDATA%\IAConector`, no desde la carpeta
  desde la que se lanza el bot);
- su propio `Database:Path`: de la carpeta de la base salen también el PIN y el canal local de administración;
- su propio log, con la variable de entorno `IACONECTOR_LOG`.

## 8. Probarlo

1. En el chat privado con el bot: `/start` y luego `/quiensoy`; debe mostrarte como `owner`.
2. `/ayuda` lista los comandos.
3. Escribe un texto cualquiera: sin la sesión controlador, el bot te dice cómo llegar a una sesión (fuera de ellas solo
   responde comandos); con ella, el texto le llega y su respuesta vuelve al privado (ver el paso 6).
4. Con herdr activo: `/sesiones`. En modo Forum, a los pocos segundos aparece un tema por sesión, con el estado del agente como ícono.
5. Con `Herdr:AllowCreateSessions: true`: `/nuevo <carpeta>` en General abre una sesión nueva y responde con el enlace a su tema.
6. Con `Herdr:Controller:Enabled: true`: más o menos un minuto después de arrancar el bot (la segunda revisión que no la encuentra) aparece la pestaña `controlador` con Claude Code y su tema. Ciérrala en herdr y en uno o dos minutos vuelve a aparecer.
   Escríbele al bot por privado «¿qué sesiones hay abiertas?»: tu mensaje recibe 👀 y la respuesta de la sesión controlador
   llega al privado, como respuesta a tu mensaje (no se repite en su tema). Si cierras la pestaña y le escribes
   enseguida, el bot responde «⏳ Abriendo controlador…», la abre y le entrega tu mensaje cuando Claude está listo. Si
   escribes `/exit` en ella, a los uno o dos minutos el bot vuelve a arrancar Claude en esa misma pestaña (si su terminal sigue en la carpeta del
   controlador; si hiciste `cd` a otra, no la toca y abre otra pestaña).

## 9. Dar acceso a otras personas

- Quien le escribe al bot sin acceso, en privado o en un grupo permitido, queda **pendiente** (se le avisa una vez al
  día si `ChatAccess:NotifyPending` es `true`).
- A tu chat privado con el bot llega un aviso con su nombre, @usuario, id y canal, y tres botones: **Lector**,
  **Operador** o **Bloquear**. A quien bloqueas, el bot lo ignora sin avisarle. Si apruebas a alguien de Telegram, el
  bot le avisa que ya tiene acceso.
- `/acceso` lista a todas las personas con su rol y estado, con botones para cambiarlo; `/acceso pendientes`, solo las
  solicitudes. Funciona solo para owners y solo en el chat privado con el bot.
- Las solicitudes que nadie aprueba se borran a los 30 días (salvo con `Retention:Days: 0`, que apaga esa limpieza),
  y no se aceptan más de 20 a la vez. Con
  `ChatAccess:AutoRegisterUnknown: false` a los desconocidos se los ignora en silencio.
- Desde una terminal del PC haces lo mismo con `iaconector admin` (pide un PIN): ver
  [Administrar el acceso desde el PC](#administrar-el-acceso-desde-el-pc).
- Para darle a alguien acceso de owner, agrégalo a `ChatAccess:Owners`. Un owner no necesita estar en
  `Telegram:ForumAllowedUserIds` para escribir en el grupo Forum.
- Grupos normales (no Forum): agrégalos a `ChatAccess:Conversations` con su chat_id.

## 10. Problemas comunes

| Síntoma | Causa probable |
|---------|----------------|
| `409 Conflict` en el log | Hay otra instancia (por ejemplo, en otro PC) o un webhook activo; deja una sola |
| El bot sale enseguida con código 3 | Ya hay otra instancia en este PC con el candado; el log dice su PID |
| El bot se cae y no vuelve | No tiene arranque automático o quedó detenido con `iaconector stop`: `iaconector status` lo dice y `iaconector restart` lo levanta |
| El bot arranca y se cierra enseguida | Falla al arrancar (por ejemplo, configuración inválida); la causa está en las últimas líneas del log (`iaconector status`). Si el log no dice nada (falta `libicu`, por ejemplo), en Linux el error queda en `journalctl --user -u iaconector` |
| «No pude procesar tu mensaje» en Telegram | La base no respondió varias veces seguidas al recibirlo; envíalo de nuevo y revisa el log |
| «No sé si tu instrucción llegó» | El bot se cortó mientras le escribía a la sesión y la instrucción quedó a la vista sin saber si se envió: revísala con `/leer` antes de repetirla |
| `iaconector admin` dice que no pudo hablar con el bot | El bot no está corriendo, corre con otra carpeta de datos (`Database:Path`) o tiene `LocalControl:Enabled: false`; el log dice al arrancar dónde abrió el canal local |
| `iaconector admin` pide esperar antes de probar el PIN | Hubo 5 PIN incorrectos seguidos; espera lo que dice o bórralo con `iaconector admin pin --reset` |
| `iaconector notify` dice que ningún tema se llama así | El tema no está abierto o se llama distinto: el mensaje lista los abiertos; `general` siempre funciona |
| `/sesiones` dice «herdr no está corriendo» | Abre herdr; el bot lo vuelve a ver solo en la siguiente revisión |
| El bot no responde y no hay error | Tu id no está en `Owners` y quedaste pendiente; o, en el grupo Forum, no eres owner ni estás en `Telegram:ForumAllowedUserIds`, y el bot te ignora sin avisar |
| No se crean temas | Falta el permiso «Gestionar temas» o el `ForumChatId` no empieza con `-100` |
| En un tema que creaste a mano el bot responde «Este tema no tiene una sesión de herdr» | Los temas son de las sesiones: sin una, el bot no hace nada con ese texto. Toca «Abrir sesión aquí» (owner, con `Herdr:AllowCreateSessions: true`) y elige la carpeta, escribe `/nuevo <carpeta>` en ese tema o vincula ahí una pestaña sin tema. El aviso sale una vez cada 6 horas por tema, y aparte para el owner |
| Error al arrancar por la base | La carpeta de `Database:Path` no existe o no tiene permiso de escritura; el log dice qué archivo intentó abrir |
| `database is locked` en el log | Otro programa tiene la base abierta con un candado (por ejemplo, un visor de SQLite con un cambio sin guardar); ciérralo |
| `/sesiones` falla | herdr no está instalado o no está en el PATH (`Herdr:ExecutablePath`; `iaconector setup` guarda su ruta completa) |
| El log dice «Telegram está apagado y no hay configuración de usuario» | Falta correr `iaconector setup` (o configurar `Telegram` en appsettings) |
| `iaconector setup`: «otro programa está leyendo los mensajes de este bot» | IAConector ya está corriendo, en este u otro PC, o el bot tiene un webhook: detenlo y reintenta |
| macOS no deja abrir `iaconector` | Vuelve a correr `install.sh` (le quita la cuarentena y lo firma) o autorízalo en Ajustes > Privacidad y seguridad |
| La respuesta a una nota de voz dice «falló la transcripción» | El log dice por qué: si no pudo cargar `whisper.dll` (o `libwhisper.so`), falta el Visual C++ Redistributable x64 en Windows o `libgomp1` en Linux, o la carpeta `runtimes` no está junto a `iaconector`: reinstala el paquete completo |
| La respuesta a una nota de voz dice «todavía estoy bajando el modelo de voz» | Es el primer arranque: el log muestra el avance de `ggml-small.bin`. Si no avanza, revisa la conexión o copia el modelo a mano (ver [Notas de voz](#notas-de-voz-el-primer-arranque)) |
| `iaconector: command not found` | `~/.local/bin` no está en tu PATH (macOS y Linux) o abriste la terminal antes de instalar (Windows) |
