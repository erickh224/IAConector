# Riesgos de seguridad

> Revisado contra el código en diciembre de 2026, después del recorte (ver el README, «Código retirado»). Cada riesgo
> dice qué lo mitiga hoy, con `archivo:línea`, o **abierto** si nada lo cubre todavía. Las rutas son relativas a la
> raíz del repo.

## Qué hay en juego

El bot le escribe a sesiones de Claude Code que corren en tu PC con tu usuario. Quien logre hablarle al bot como owner
puede pedirle a Claude Code que lea, edite o ejecute lo que tu usuario puede. Todo lo demás de este documento se
ordena alrededor de eso: quién llega a ser owner, qué puede hacer un owner desde el chat y qué sale del PC.

## 1. Quién le habla al bot

| Riesgo | Estado | Evidencia |
|--------|--------|-----------|
| Un desconocido le escribe al bot | Mitigado: el acceso es cerrado por defecto; sin owners no pasa nadie y el log lo avisa al arrancar | `IAConector.Application/Modules/Identity/ChatAccessAppService.cs:168` |
| Un desconocido llena la base de solicitudes | Mitigado: tope de pendientes y borrado a los 30 días | `ChatAccessAppService.cs:192`, `IAConector.Infra.EntityFramework/Repositories/DataRetentionStore.cs:23` |
| Alguien del grupo de temas que no es owner escribe en él | Mitigado: en el grupo Forum solo pasan los owners y `Telegram:ForumAllowedUserIds` | `ChatAccessAppService.cs:45` |
| Un grupo cualquiera agrega al bot | Mitigado: los grupos fuera de `ChatAccess:Conversations` se rechazan salvo `AllowUnlistedGroups` | `ChatAccessAppService.cs:121`, `ChatAccessAppService.cs:184` |
| El bot sigue dentro de un grupo no autorizado | **Abierto**: no sale solo (`leaveChat`); solo ignora los mensajes | — |
| Se autoriza por @usuario, que puede cambiar | Mitigado: se autoriza por el id numérico de Telegram | `ChatAccessAppService.cs:45`, `ChatAccessAppService.cs:231` |
| Alguien roba la cuenta de Telegram de un owner | **Abierto**: no hay segundo factor para las acciones sobre sesiones; la defensa es la de tu cuenta de Telegram (verificación en dos pasos) | — |
| Rate limit por persona | **Abierto**: hay límite de envío hacia Telegram, no de mensajes entrantes por persona | — |

## 2. Qué puede hacer un owner desde el chat

| Riesgo | Estado | Evidencia |
|--------|--------|-----------|
| Alguien que no es owner maneja sesiones | Mitigado: entregar mensajes a una sesión, los comandos de sesión y sus botones piden rol owner | `IAConector.Application/Modules/ChatInbound/ChatInboundAppService.cs:196`, `IAConector.Application/Modules/ChatCommands/AgentSessionCommandManager.cs:160`, `IAConector.Application/Modules/ChatCommands/ChatCommandManager.cs:88` |
| El bot escribe en cualquier pestaña de herdr | Mitigado: por defecto solo en las de `Herdr:WritableSessionNames` (las que abre el bot y la controlador siempre) | `IAConector.Application/Modules/HerdrSessions/HerdrSessionManager.cs:60` |
| El bot ve sesiones fuera de tu carpeta de trabajo | Mitigado: solo lista agentes cuyo directorio está bajo `Herdr:AllowedRootPath` | `HerdrSessionManager.cs:38` |
| `/nuevo` abre una sesión fuera de la carpeta de trabajo | Mitigado: la carpeta se resuelve con enlaces y `..` antes de compararla con la raíz | `IAConector.Application/Modules/ChatCommands/AgentSessionCreationManager.cs:181`, `AgentSessionCreationManager.cs:190` |
| `/si` amplía permisos sin querer | Mitigado: nunca elige «don't ask again», «auto-accept» ni «bypass» | `AgentSessionCommandManager.cs:503` |
| `/modo` pone una sesión sin permisos | Mitigado: desde el chat solo `auto` o `manual`, nunca `bypass` | `IAConector.Application/Modules/HerdrSessions/HerdrDelegationCoordinator.cs:1185` |
| Inyección de prompt: Claude Code lee archivos, issues o páginas con instrucciones escondidas | **Abierto por diseño**: el bot no filtra lo que lee Claude Code. La defensa es la de Claude Code (modo `manual` con permisos que llegan como botones) y no dejar sesiones en `auto` en repos que no son tuyos | — |
| Una nota de voz mal entendida llega a la sesión como orden | **Aceptado, decisión de producto**: la transcripción va a la sesión sin pedir confirmación, igual que un texto escrito, y con la sesión en `auto` Claude Code actúa sin preguntar. Lo acotan que solo un owner entrega mensajes a una sesión, que el bot responde siempre «🎙️ Entendí: …» con lo que recibió la sesión (si no es lo que dijiste, frénala con `/parar` o responde `/no` al permiso) y que la sesión en `manual` pide permiso para cada acción. Las órdenes delicadas, mejor escritas | `IAConector.Application/Modules/SessionMedia/SessionAttachmentInbox.cs:223`, `SessionAttachmentInbox.cs:229`, `IAConector.Application/Modules/ChatInbound/ChatInboundAppService.cs:196` |
| Lo que escribes por privado llega a la sesión controlador | **Aceptado, decisión de producto** (`Herdr:Controller:AnswerPrivateChat`, `true` por defecto): el chat privado del owner es otra puerta a la sesión controlador, que trabaja en la carpeta de `Herdr:Controller:Folder` (la raíz de `Herdr:AllowedRootPath`, si está vacía) y desde ahí puede tocar lo que tu usuario alcance. No da más poder que su tema (solo owners, el mismo camino, la misma cola y los mismos permisos con botones), pero cambia qué pasa con un mensaje suelto: antes el privado solo respondía el aviso; ahora un texto, una nota de voz mal entendida o un `/comando` mal escrito que el bot no reconoce llegan a la controlador y, si está en `auto`, actúa sin preguntar. Lo acotan que solo llega lo de un owner y solo desde su chat privado (no General ni los grupos), que la reacción 👀 y el «🎙️ Entendí: …» muestran qué recibió, y que con `AnswerPrivateChat: false` el privado vuelve a responder solo comandos. Deja la controlador en `manual` si dictas por voz. Ojo con `/exit`: como cualquier `/comando` que el bot no tiene, llega a Claude Code y lo cierra; la pestaña queda sin Claude y el bot no abre otra (avisa en el log), así que el privado responde «no disponible» hasta que arranques Claude en ella o la cierres | `IAConector.Application/Modules/ChatInbound/ChatInboundAppService.cs:135`, `ChatInboundAppService.cs:196`, `IAConector.Application/Modules/HerdrSessions/HerdrControllerSessionManager.cs:27` |
| Un adjunto con nombre malicioso escribe fuera del inbox | Mitigado: el nombre se limpia y el archivo se crea sin pisar otro | `IAConector.Application/Modules/SessionMedia/SessionAttachmentInbox.cs:168`, `SessionAttachmentInbox.cs:180` |

## 3. Qué sale del PC

| Riesgo | Estado | Evidencia |
|--------|--------|-----------|
| Una respuesta de la sesión manda un archivo cualquiera del disco | Mitigado: solo archivos bajo `Herdr:AllowedRootPath` o la carpeta de la sesión, ya resueltos los enlaces, que de verdad son imagen o PDF, hasta 5 y de hasta 10 MB | `IAConector.Application/Modules/SessionMedia/SessionFilePaths.cs:37`, `SessionFilePaths.cs:59`, `IAConector.Application/Modules/SessionMedia/ReferencedFileFinder.cs:12`, `ReferencedFileFinder.cs:133` |
| El audio de una nota de voz va a un servicio de transcripción | Mitigado: se transcribe en el PC con whisper.cpp, en la CPU; lo único que el bot baja de internet es el modelo, una vez. El audio sí pasa por Telegram, como cualquier mensaje | `IAConector.Infra.Whisper/WhisperVoiceTranscriber.cs:61`, `WhisperVoiceTranscriber.cs:68` |
| Lo que responde Claude Code (que puede incluir secretos que leyó) queda en Telegram | **Abierto por diseño**: los chats con bots no tienen cifrado de extremo a extremo y todos los miembros del grupo ven los temas. Mantén el grupo solo para ti | — |
| El PDF de una respuesta carga contenido remoto o ejecuta scripts | Mitigado: HTML escapado con una política de contenido que no deja cargar nada de afuera | `IAConector.Infra.Documents/Pdf/MarkdownHtml.cs:9` |
| El token del bot aparece en el log | Mitigado: la API de Telegram lo exige en la URL, pero las librerías solo escriben a partir de `Warning` y el código propio no la registra | `IAConector.Infra.Telegram/TelegramBotApi.cs:342`, `IAConector.Worker/Hosting/BotLog.cs:50` |

## 4. Puertos y administración local

| Riesgo | Estado | Evidencia |
|--------|--------|-----------|
| Un puerto abierto en la red | Mitigado: sin webhook no se abre ninguno; con webhook, en `127.0.0.1` por defecto y con aviso si se abre a la red | `IAConector.Application/Services/Http/InboundHttpPlan.cs:9`, `IAConector.Application/Options/InboundHttpOptions.cs:10`, `IAConector.Worker/Http/OnDemandHttpServer.cs:81` |
| Updates falsos al webhook | Mitigado: el secreto es obligatorio para arrancar en modo webhook y se compara en tiempo constante | `IAConector.Infra.Telegram/Options/TelegramOptionsValidator.cs:8`, `IAConector.Infra.Telegram/TelegramInboundAdapter.cs:90` |
| Otro usuario del PC usa el canal de administración | Mitigado: tubería con permisos solo para tu usuario y primera instancia propia (Windows); socket `600` en carpeta `700` (macOS, Linux) | `IAConector.Infra.LocalControl/ConnectionListeners.cs:25`, `ConnectionListeners.cs:26`, `ConnectionListeners.cs:90`, `ConnectionListeners.cs:99` |
| Fuerza bruta del PIN | Mitigado: PBKDF2-SHA256 con 600 000 iteraciones, pausa tras 5 fallos que se dobla hasta 24 h, archivo solo para tu usuario | `IAConector.Application/Modules/LocalAdmin/AdminPinFile.cs:31`, `AdminPinFile.cs:39`, `AdminPinFile.cs:43`, `AdminPinFile.cs:278` |
| Un código de vinculación robado | Mitigado: un solo uso, 10 minutos, guardado como huella y comparado en tiempo constante | `IAConector.Application/Modules/Pairing/PairingCoordinator.cs:14`, `IAConector.Application/Modules/Pairing/PairingCodes.cs:34` |
| Una versión falsa en la carpeta de actualizaciones | **Abierto**: la app ofrece la versión que encuentre en la carpeta de `Updates:Source` (Velopack con `SimpleFileSource`) y la instala cuando tocas «Actualizar y reiniciar», sin firma que la verifique. Quien pueda escribir en esa carpeta puede meter una versión. Usa una carpeta solo tuya | `IAConector.Desktop/Services/Updates/VelopackAppUpdater.cs:15` |
| Un modelo de voz alterado o cortado | Mitigado: se baja de una revisión fija de `ggerganov/whisper.cpp` en Hugging Face, a un archivo temporal, y solo pasa a su lugar si coinciden el tamaño y el SHA-256 fijados en el código. Con `Voice:ModelPath` el archivo lo eliges tú y no se verifica | `IAConector.Infra.Whisper/WhisperModelCatalog.cs:9`, `IAConector.Infra.Whisper/WhisperModelStore.cs:117`, `WhisperModelStore.cs:122`, `WhisperModelStore.cs:174` |
| La bajada del modelo de voz (~466 MB) llena el disco | Mitigado: antes de bajar revisa que queden libres el modelo y 200 MB más; si no, no baja y el log lo dice. `Voice:Enabled: false` no baja nada | `IAConector.Infra.Whisper/WhisperModelStore.cs:112` |
| Instalar herdr o Claude Code baja y corre un script de internet | **Aceptado, con tu permiso**: la app corre los instaladores oficiales (`irm … \| iex` en Windows, `curl … \| sh` o `\| bash` en macOS y Linux) solo después de mostrarte el comando y de que toques «Instalar ahora» | `IAConector.Desktop/Services/ToolInstaller.cs:15`, `ToolInstaller.cs:18` |
| Un programa con tu mismo usuario lee la base o `config.json` | **Aceptado**: el PIN no protege de eso. En macOS y Linux `config.json` queda en `600`; en Windows hereda los permisos de tu perfil | `IAConector.Application/Services/Hosting/UserConfigFile.cs:92`, `UserConfigFile.cs:100` |

## 5. Secretos

| Riesgo | Estado | Evidencia |
|--------|--------|-----------|
| Secretos en el repo | Mitigado: los appsettings locales están en `.gitignore` y `git log --all -- '*appsettings.Development.json'` no devuelve ningún commit | `.gitignore:266` |
| Llaves de servicios que el producto ya no usa (Anthropic, OpenAI, WhatsApp, PostgreSQL) | **Abierto, fuera del código**: el backlog anterior las daba por expuestas y con la rotación diferida; nadie usa ya esas cuentas desde el bot. Revócalas en cada proveedor y bórralas de tus appsettings y `config.json`. La de OpenAI ya está dada de baja: basta borrarla. En diciembre de 2026, el `IAConector.Worker/appsettings.Development.json` local de desarrollo todavía tenía las secciones `Anthropic`, `OpenAiSpeech`, `WhatsApp`, `ConnectionStrings` y `ElasticApm` (revisado solo por nombre de sección, sin abrir los valores) | — |
| El token del bot en `config.json` | **Aceptado**: es el único secreto que necesita el bot; si se filtra, `/revoke` en @BotFather y `iaconector setup` | — |

## Pendientes, en orden

1. Revocar las llaves de servicios retirados (sección 5).
2. Rate limit de mensajes entrantes por persona (sección 1).
3. Salir de los grupos no autorizados con `leaveChat` y avisar al owner (sección 1).
4. Firmar el instalador y verificar las versiones de la carpeta de actualizaciones (sección 4; IAC-113 del backlog).
