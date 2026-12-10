# Backlog — IAConector

> Tablero único de mejoras. Toda idea nueva entra acá como una fila con ID nuevo.
> Convenciones y estados: [`README.md`](README.md). Contexto: [`00-ARQUITECTURA-OBJETIVO.md`](00-ARQUITECTURA-OBJETIVO.md). Plan: [`01-PLAN-AGENTE-LOCAL-MCP.md`](01-PLAN-AGENTE-LOCAL-MCP.md).

**Prioridades:** `P0` bloqueante (seguridad o impide avanzar) · `P1` necesario para la meta · `P2` mejora clara · `P3` nice to have.

Última actualización: 2026-08-16 (IAC-100/101 auditoría + modo agente).

---

## Fase 0 — Seguridad (P0, bloqueante)

Diseño completo de esta fase: [`02-AUTENTICACION-AUTORIZACION.md`](02-AUTENTICACION-AUTORIZACION.md).

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-01 | Allowlist **fail-closed** por identidad de canal | P0 | ✅ | `ChatAccess:Owners` + identidades en base. Sin owners y sin identidades activas no pasa nadie |
| IAC-02 | Resolución de identidad y política de acceso comunes a los 3 canales | P0 | ✅ | `ChatIdentityManager` + `ChatAccessAppService` en `Application/Modules/Identity/`, invocados desde `ChatAssistantAppService` (único choke point) |
| IAC-03 | Activar `ApiKeyMiddleware` en `Program.cs` | P0 | ✅ | Activo, con exclusiones corregidas (IAC-89 / IAC-90). Los `/api/v1/*` que no sean webhooks piden `X-API-KEY-IAConector` |
| IAC-04 | **Rotar** las claves commiteadas (Anthropic, Telegram, WhatsApp, PostgreSQL) | P0 | 🧊 | **Diferido por decisión (2026-08-13):** se usan en desarrollo, se rotan al cierre del proyecto. No olvidar: es requisito de salida |
| IAC-05 | Secretos a `user-secrets` / variables de entorno; `appsettings.Development.json` fuera de git | P1 | 🧊 | Diferido junto con IAC-04 |
| IAC-06 | Auditoría del acceso en `chat_interactions` | P1 | ✅ | `authorized`, `access_outcome`, `sender_role`, `principal_id` + índices `(channel, sender_id)` y `created_at`. Los rechazos quedan con estado `denied` |
| IAC-07 | Rate limit por usuario (mensajes/min y tokens/día) | P1 | ⬜ | Aplica también a usuarios autorizados |
| IAC-08 | Validar firma de WhatsApp (`AppSecret`) y JWT de Google Chat | **P0** | ⬜ | Sube a P0: al excluir los webhooks de la API key (IAC-89), la firma propia de cada canal pasa a ser su **única** autenticación. Telegram ya tiene `WebhookSecretToken`; WhatsApp y Google Chat no validan nada |
| IAC-09 | Modelo multicanal `ChatPrincipal` + `ChatIdentity` + `ChatConversation` + migración | P1 | ✅ | Migración `AddChatAccessModel`. Canal como texto: sumar WhatsApp/correo no requiere migración |
| IAC-09b | `ICurrentChatUser` scoped (análogo a `ICurrentUserContext`) | P1 | ✅ | `Domain/Services/Security/` + impl en `Application/Services/Security/` |
| IAC-09c | Enrolamiento: alta `pending` + aprobación por botón del owner | P2 | ⬜ | El alta `pending` ya se crea sola y `BootstrapAsync` las lista al arrancar; falta el botón (reusa la infra de la Fase 3) |
| IAC-09d | Enrolamiento alternativo: `/invitar <rol>` + `/vincular <codigo>` de un solo uso | P3 | ⬜ | Código con expiración de 15 min |
| IAC-09e | Roles + matriz de capacidades (`owner`/`operator`/`reader`/`guest`) | P1 | ✅ | Roles y `MinimumRole` aplicados. La matriz **por herramienta** llega con `IToolPolicy` (IAC-49) |
| IAC-09f | Comandos de admin: `/usuarios`, `/aprobar`, `/bloquear`, `/rol` | P2 | ⬜ | Hoy se aprueba por SQL o config. `/quiensoy` ya existe (IAC-12) |
| IAC-09g | Reglas de grupo: chat permitido **y** remitente autorizado | P1 | ✅ | `InboundChatMessage.IsGroupConversation` + `ChatConversation`. Falta apagar tools sensibles en grupo (llega con IAC-49) |
| IAC-09h | Salir solo (`leaveChat`) de grupos no autorizados + avisar al owner | P3 | ⬜ | |
| IAC-09i | Autorizar el `callback_query` de aprobación contra el dueño del job | P0 | ⬜ | Si no, cualquiera del grupo aprueba tu shell. Va junto con IAC-50 |

## Fase 1 — Sesiones, cola y UX

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-10 | `ClaudeRequest.Messages[]` multi-turno (reemplaza `UserContent`) | P1 | ✅ | + `ClaudeMessage` con `RawContentJson` para reenviar turnos del asistente sin modificar |
| IAC-11 | Entidades `AgentSession` + `AgentMessage` + persistencia del `content` completo | P1 | ✅ | Migración `AddAgentSessions`. `AgentSessionManager` en `Modules/AgentSessions/` |
| IAC-12 | Comandos `/nuevo`, `/estado`, `/ayuda`, `/quiensoy` | P1 | ✅ | `ChatCommandManager`. Se resuelven sin llamar al modelo. `/cancelar` llega con la cola (IAC-14) |
| IAC-13 | Expiración de sesión por inactividad | P2 | ✅ | `ChatAssistant:SessionIdleTimeoutMinutes` (120 por defecto). Se evalúa al tomar la sesión |
| IAC-14 | Tabla `agent_jobs` + `AgentJobProcessorService` con lease y reintentos | P1 | ✅ | Reemplaza el `Task.Run` de `ChatWebhookBackgroundProcessor`. Claim atómico vía `UPDATE ... RETURNING` + `FOR UPDATE SKIP LOCKED` (sirve con más de un worker). WhatsApp y Telegram ahora encolan; Google Chat sigue síncrono (no puede pasar por cola, responde en el mismo request) |
| IAC-15 | Recuperación al arranque de jobs con lease vencido | P1 | ✅ | `IAgentJobQueue.ReapExpiredLeasesAsync`: al arrancar y cada `ReapEveryNEmptyPolls` polls vacíos. Con reintentos disponibles vuelve a `queued`; si no, a `failed` |
| IAC-16 | `sendChatAction: typing` mientras corre el job | P2 | ✅ | `IChatTypingIndicator` (nueva abstracción, sólo Telegram la implementa por ahora). Unificado con IAC-17 en `ProcessingFeedback` |
| IAC-17 | Mensaje de progreso editable (`editMessageText`), throttled a 3–5s | P1 | ✅ | `IChatProgressReporter` + `ProcessingFeedback` (`Modules/ChatAssistant/`): a partir del 2do tick (~4s) manda un mensaje con el tiempo transcurrido y lo va editando; al terminar lo cierra con un aviso en vez de dejarlo colgado. La respuesta real llega como mensaje aparte |
| IAC-18 | Trocear respuestas > 4096 caracteres en vez de truncar | P2 | ⬜ | Hoy `MaxResponseChars` corta y avisa |
| IAC-19 | `TelegramUpdateParser` soporta `callback_query` + `edited_message` | P1 | ⬜ | Necesario para los botones de aprobación |
| IAC-19b | El historial no incluye el contenido de los adjuntos | P2 | ⬜ | El adjunto aplica sólo al turno en que llega: en el siguiente, el modelo ya no lo ve. Guardar 100k caracteres por mensaje sería peor |
| IAC-19c | Los turnos intermedios de herramientas no quedan en el historial | P2 | ⬜ | Se persiste el turno final del asistente; los `tool_use`/`tool_result` de las rondas intermedias se pierden |
| IAC-19d | `AgentJobProcessorService` sin timeout duro por job | P2 | ⬜ | Hoy depende del `Anthropic:TimeoutSeconds` (600s) + el lease/reaper para recuperar workers caídos. Un job que cuelga sin tirar excepción ocupa el lease hasta que venza |
| IAC-19e | Sin superficie de inspección de `agent_jobs` (listar, ver detalle, reintentar a mano) | P3 | ⬜ | Hoy sólo se puede mirar por SQL. El repo hermano tiene `CommandQueueAppService` con list/detail — copiar la forma si hace falta |

## Cliente de Anthropic (puesta al día)

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-20 | Modelo por tipo de tarea: `claude-opus-5` agéntico, `claude-sonnet-5` chat | P1 | 🔨 | `ClaudeRequest.Model` y `ChatAssistant:Model` ya permiten override por llamada; falta elegir el modelo según el tipo de tarea |
| IAC-21 | `output_config.effort` configurable (`low`…`xhigh`) | P1 | ✅ | `ChatAssistant:Effort` (arranca en `medium`) |
| IAC-22 | `max_tokens` a 64000 en tareas agénticas + **streaming SSE** | P1 | ⬜ | Hoy `ChatAssistant:MaxTokens` = 8192. Subirlo exige streaming |
| IAC-23 | Prompt caching: `cache_control` al final del system prompt; exponer métricas de caché | P1 | ✅ | System va como bloque con `cache_control`. `/estado` muestra los tokens leídos de caché |
| IAC-24 | Manejar `stop_reason` antes de leer contenido (`refusal`, `pause_turn`, `max_tokens`) | P1 | ✅ | `refusal` (con categoría), `max_tokens` y rondas agotadas se avisan al usuario. `pause_turn` queda para cuando haya server tools |
| IAC-25 | `fallbacks: "default"` + beta `server-side-fallback-2026-07-01` | P2 | ⬜ | Un refusal de categoría cyber se reintenta solo en Opus 4.8 |
| IAC-26 | **Bug**: concatenar todos los bloques `text`, no sólo el primero | P1 | ✅ | `ExtractText()` une todos los bloques |
| IAC-27 | **Bug**: distinguir "terminó" de "se acabaron las rondas de tools" y avisar | P2 | ✅ | `ClaudeStopReason.ToolRoundsExhausted` + aviso en el chat |
| IAC-28 | Tool results paralelos: ejecutar concurrente y devolver todos en **un** mensaje user | P2 | ⬜ | Hoy se ejecutan en serie; separarlos entrena a Claude a no paralelizar |
| IAC-29 | `is_error: true` en tool results fallidos en vez de texto plano de error | P2 | ✅ | |
| IAC-30 | Subir el timeout del `HttpClient` de Anthropic (default 100s) | P1 | ✅ | `Anthropic:TimeoutSeconds` = 600 |
| IAC-31 | `task_budget` (beta `task-budgets-2026-03-13`) para acotar loops agénticos | P3 | ⬜ | Mínimo 20k tokens |

## Fase 2 — MCP remoto

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-35 | `mcp_servers[]` + `mcp_toolset` en `ClaudeClient` (beta `mcp-client-2025-11-20`) | P1 | ✅ | `ClaudeMcpServer` en abstractions; el header beta sólo se manda si hay servers configurados |
| IAC-36 | Tabla `mcp_server_config` + config por scope (global / por usuario) | P1 | ✅ | `McpServerConfig` + migración `AddMcpServerConfig`. Sólo scope global por ahora (no hay multiusuario todavía — IAC-70) |
| IAC-37 | Credenciales MCP cifradas en reposo (DataProtection / DPAPI) | P0 | ✅ | `IDataProtectionProvider`, claves persistidas en `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys`. El token nunca se escribe por chat, sólo por `Mcp:Servers` en config (mismo lugar donde ya viven los otros secretos) |
| IAC-38 | Comandos `/mcp`, `/mcp on\|off <name>` | P2 | ✅ | Listar: operator+. Prender/apagar: sólo owner |
| IAC-39 | Registrar `mcp_tool_use` / `mcp_tool_result` en `agent_tool_calls` | P2 | ⬜ | Hoy queda implícito en `AgentMessage.RawContentJson` (el turno completo se persiste); falta una tabla dedicada para auditar/filtrar por tool |
| IAC-39b | URL del MCP de Linear sin verificar | P1 | ✅ | URL confirmada (`https://mcp.linear.app/mcp`) y auth confirmada como OAuth 2.0 completo (no Personal API Key como bearer), inspeccionando el `mcpOAuth` de las credenciales de esta misma sesión de Claude Code (`authorizationServerUrl`/`resourceMetadataUrl`, patrón RFC 8414/9728). Implementado en IAC-93 |

## Fase 3 — MCP local + permisos

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-45 | Proyecto `IAConector.Infra.Mcp`: JSON-RPC 2.0 sobre stdio | P1 | ⬜ | `initialize` / `tools/list` / `tools/call` / `ping` |
| IAC-46 | Ciclo de vida de procesos MCP: lazy start, reinicio con backoff, kill del árbol | P1 | ⬜ | |
| IAC-47 | Transporte HTTP/SSE para MCP locales con puerto | P3 | ⬜ | |
| IAC-48 | `ToolRegistry` con namespacing `mcp__<server>__<tool>` | P1 | ⬜ | |
| IAC-49 | `IToolPolicy` con reglas `allow`/`ask`/`deny` por patrón | P0 | ⬜ | Bloqueante para Fase 4 |
| IAC-50 | `IApprovalGate` + botones inline + `TaskCompletionSource` + timeout | P0 | ⬜ | |
| IAC-51 | "Permitir siempre (esta sesión)" con alcance de sesión | P2 | ⬜ | |
| IAC-52 | `IWorkspaceGuard`: canonicalización y confinamiento de rutas | P0 | ⬜ | Extraer de `ILocalKnowledgeStore` |
| IAC-53 | Manejar > 40 tools (habilitación por sesión, o tool search + `defer_loading`) | P3 | ⬜ | Decidir cuando pase, no antes |

## Fase 4 — Agente local

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-60 | `ILocalAgentRunner` + `AgentEvent` en abstractions | P1 | ⬜ | |
| IAC-61 | `IAConector.Infra.ClaudeCode`: CLI headless + parseo `stream-json` | P1 | ⬜ | **Verificar flags con `claude --help`**; dejarlos en config |
| IAC-62 | Tool `run_agent_task` (siempre `ask`) | P1 | ⬜ | |
| IAC-63 | Catálogo `Workspaces` por nombre (el path nunca viene del modelo) | P0 | ⬜ | Elimina el path traversal de raíz |
| IAC-64 | Continuidad de sesión del agente entre mensajes (`--resume`) | P2 | ⬜ | |
| IAC-65 | Timeout duro + `Kill(entireProcessTree: true)` | P1 | ⬜ | |
| IAC-66 | Resumen del resultado (no el log completo) de vuelta al modelo | P2 | ⬜ | Si no, el contexto se llena de ruido |
| IAC-67 | Fallback a sidecar Node/Python con Claude Agent SDK | P3 | ⬜ | Sólo si el CLI queda corto |

## Fase 5 — Escala y operación

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-70 | Multiusuario: sesión, credenciales y workspaces por usuario | P3 | ⬜ | |
| IAC-71 | Presupuesto de gasto por sesión/día con corte y aviso | P2 | ⬜ | |
| IAC-72 | Elastic APM: spans por tool call, tokens, tasa de aprobación | P3 | ⬜ | Ya está cableado, `Enabled=false` |
| IAC-73 | Modo gateway (nube) + worker (máquina) por WebSocket saliente | P3 | ⬜ | `app.UseWebSockets()` ya está |
| IAC-74 | Aprobaciones en WhatsApp (botones interactivos) y Google Chat (cards) | P3 | ⬜ | |

## Deuda técnica y calidad

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-80 | Tests del módulo `ChatAssistant` / `Identity` / `AgentSessions` | P2 | ⬜ | Hoy sólo hay tests del CRUD Users de la plantilla |
| IAC-81 | Health check real (`/health`) — el proyecto no está en la solución | P2 | ⬜ | El comentario de `docker-compose.yml` miente |
| IAC-82 | CORS `AllowAnyOrigin` → orígenes explícitos | P2 | ⬜ | |
| IAC-83 | Sacar el CRUD `Users` de la plantilla si no se usa | P3 | ⬜ | |
| IAC-84 | Quitar el nombre heredado de la plantilla de proyectos, carpetas y namespaces | P3 | ✅ | 2026-12-10: proyectos `IAConector.Abstractions` e `IAConector.Infra.*`; header de API key `X-API-KEY-IAConector` |
| IAC-85 | Actualizar `README.md` raíz (describe la plantilla, no el producto) | P2 | ⬜ | |
| IAC-86 | Extracción de documentos: OCR / Office (hoy sólo `text/*` y multimodal) | P3 | ⬜ | |
| IAC-87 | Reintentos con backoff ante 429/529 de Anthropic | P2 | ⬜ | Hoy lanza excepción directa |
| IAC-88 | `System.Security.Cryptography.Xml` 10.0.6 con vulnerabilidades conocidas de severidad alta | P1 | ✅ | Subido a **10.0.11** en `Directory.Build.props`. `dotnet list package --vulnerable --include-transitive` da cero en los 11 proyectos. El paquete no se usa en el código: candidato a eliminarse |
| IAC-89 | **Excluir los webhooks del `ApiKeyMiddleware`** | P0 | ✅ | Telegram/WhatsApp/Google Chat no pueden mandar un header propietario. El match de rutas ahora es por segmento completo |
| IAC-90 | Excluir `/swagger` sólo en Development | P2 | ✅ | Abierto en Development, detrás de la key en productivo |
| IAC-91 | El proyecto no está bajo control de versiones | **P1** | ✅ | `git init` + commits hechos. Historial: estado inicial (acceso multicanal + memoria + fix Npgsql), cola durable + progreso editable, Fase 2 MCP remoto |
| IAC-92 | **Bug sistémico**: `Npgsql.EnableLegacyTimestampBehavior=true` corrompía toda comparación de fechas contra `DateTime.UtcNow` | **P0** | ✅ | Heredado de la plantilla en `PostgreSqlOptionsConfigurator.cs`. Hacía que `timestamptz` se materialice como `Kind=Local` en vez de `Kind=Utc`; restar `DateTime` no mira el `Kind`, así que cada cálculo de "cuánto pasó" quedaba corrido por el offset horario de la máquina (4h en `America/Santiago`, invierno). Causa real de que las sesiones se cerraran solas a los pocos segundos pese a `SessionIdleTimeoutMinutes=120`. Diagnosticado guardando el detalle (`timeout`, segundos transcurridos, `DateTimeKind` de cada valor) en `closed_reason` y comparando contra el tiempo real. Afectaba potencialmente cualquier lógica futura que compare una fecha de la base contra la hora actual, no sólo sesiones |
| IAC-93 | **Fase 2b: flow OAuth 2.0 completo para MCP** (Linear y cualquier server compatible) | P1 | ✅ | `McpServerConfig` ganó `AuthKind`/`ProtectedRefreshToken`/`AccessTokenExpiresAtUtc`/`OAuthClientId`/`ProtectedOAuthClientSecret`/`OAuthAuthorizationEndpoint`/`OAuthTokenEndpoint` (migración `AddMcpOAuth`). `McpServerManager` hace discovery genérico (RFC 9728 recurso protegido + RFC 8414 authorization server) y registro dinámico de cliente (RFC 7591) la primera vez que se conecta un server — el client_id/secret quedan guardados y NO se re-registran en cada intento. PKCE (S256) siempre. El flowId de `/mcp connect <nombre>` se usa directo como `state` de OAuth (sirve de CSRF check gratis, sin nonce aparte) y se guarda en `IMcpOAuthFlowCache` (in-memory, TTL 10 min, un solo uso). Nuevo endpoint público `GET /api/v1/mcp/oauth-callback` (excluido del `ApiKeyMiddleware` — el navegador de Linear no manda nuestro header; el flowId de un solo uso es la protección). `GetEnabledServersAsync` refresca el access_token automáticamente (skew de 2 min) antes de cada turno; si el refresh falla, ese server se omite del turno en vez de romper la conversación entera. Decisión explícita: NO se reusó el token OAuth de esta sesión de Claude Code (está atado al client_id/secret de Claude Code, no del bot — se habría roto sin aviso al expirar) |
| IAC-94 | Probar el flow OAuth de Linear de punta a punta | P1 | ✅ | Confirmado contra Linear real: discovery (RFC 9728/8414), registro dinámico de cliente (RFC 7591), PKCE y el intercambio código→token funcionaron de punta a punta. `mcp_server_configs` quedó con `auth_kind=oauth`, access_token y refresh_token guardados (expira ~24hs, se refresca solo). Faltaba completar el login desde un navegador en la misma PC (ver IAC-95) — desde el celular el callback a `localhost` nunca llega |
| IAC-96 | **Fase 3: MCP local (stdio) + política de permisos** | P1 | 🔨 | Nuevo proyecto `IAConector.Infra.Mcp`: cliente stdio con framing JSON-RPC 2.0 línea por línea (handshake `initialize`+`notifications/initialized`, `tools/list`, `tools/call`, restart lazy con piso de 3s entre reintentos, kill de árbol de proceso al apagar). `IMcpLocalToolProvider` agrega tools de todos los servers `Mcp:Local` habilitados con namespacing `mcp__<server>__<tool>`. `ToolPolicyOptions` (default + reglas glob simple `*`) evaluadas por `IToolPolicyManager`. `IApprovalGate` (singleton, `TaskCompletionSource` en memoria, timeout 10 min) bloquea la tool call hasta que llega la decisión. Telegram: `callback_query` sumado a `allowed_updates` (antes sólo `message`/`edited_message` — sin esto los botones nunca hubieran llegado), botones inline vía `SendTextWithButtonsAsync`, resolución vía `AnswerCallbackQueryAsync` + edición del mensaje, todo ruteado por fuera del pipeline normal de mensajes (no crea `AgentJob`). `IWorkspaceGuard` (ahora `WorkspaceGuard` en IAConector.Abstractions) extraído de `LocalKnowledgeStore` para reutilizarse en cualquier tool con paths. Todo esto pasa por `ExecuteGatedToolAsync` en `ChatAssistantAppService`, el único punto de entrada para ejecutar una tool (local knowledge o MCP local). Compila limpio, 11/11 tests, smoke test de arranque ok — pero **no probado contra un server MCP local real** (`Mcp:Local` vacío por defecto; hace falta Node/npx o similar en la máquina para un server tipo `@modelcontextprotocol/server-filesystem`). Falta: (1) configurar un server de prueba y confirmar `tools/list`/`tools/call` reales, (2) probar el flujo `ask` de punta a punta con los botones de Telegram, (3) confirmar que `*delete*` → deny nunca llega a ejecutarse. **Bug real encontrado y arreglado antes de la primera prueba**: en Windows, `npx`/`npm`/`yarn` son shims `.cmd`, y `Process.Start` sin `UseShellExecute` no puede ejecutarlos directo (`CreateProcess` no sabe correr un `.cmd` como si fuera un binario) — verificado a mano con PowerShell antes de asumir nada. Arreglado ruteando por `cmd.exe /c` cuando `OperatingSystem.IsWindows()`. Configurado `Mcp:Local` con un server `filesystem` (`@modelcontextprotocol/server-filesystem`) apuntando a `C:\Users\<usuario>\Downloads` para probar — paquete de npm pre-cacheado a mano para que el primer uso real (por Telegram) no pise el timeout de 30s de la primera descarga |
| IAC-97 | `AgentJob.Status` no refleja `awaiting_approval` mientras se espera un botón | P2 | ⬜ | El plan original preveía este estado para observabilidad (que `/estado` o una vista admin muestre "esperando aprobación" en vez de verse colgado). El mecanismo real de bloqueo/resume es el `TaskCompletionSource` en memoria de `IApprovalGate` (que sí funciona); lo que falta es sólo el reflejo cosmético en la fila del job, que requeriría pasar el `jobId` hasta el loop de tools — se difirió a propósito para no acoplar capas por una mejora sólo de UI |
| IAC-98 | Sin comando de chat para listar/prender-apagar servers MCP **locales** | P2 | ⬜ | `/mcp` hoy sólo muestra los remotos (`IMcpServerManager`). Los locales (`IMcpLocalToolProvider`) no tienen equivalente — se administran únicamente por `Mcp:Local` en config. Agregar cuando haga falta operarlos desde el chat |
| IAC-95 | El link de "/mcp connect" no se puede completar desde el celular | P2 | ⬜ | El redirect_uri apunta a `http://localhost:5180/...` (la máquina que corre el bot). Si abrís el link de Telegram desde el navegador del **celular**, "localhost" ahí es el celular, no la PC — el login en Linear sale bien pero el callback nunca llega al bot y el token no se guarda. Mientras el bot corra sólo en local, este paso puntual (conectar un MCP nuevo, no el uso diario) hay que completarlo desde un navegador en la misma PC. Si más adelante se quiere 100% desde el celular, hace falta que `Mcp:PublicBaseUrl` sea una URL pública real (ngrok en dev, el deploy en prod) en vez de `localhost` |
| IAC-99 | **Fase 4: agente local vía Claude Code headless** (`run_agent_task`) | P1 | 🔨 | Nuevo proyecto `IAConector.Infra.ClaudeCode`: lanza `claude -p "<prompt>" --output-format stream-json --permission-mode acceptEdits --allowedTools "Read Edit Bash(git *) Bash(dotnet build*) Bash(dotnet test*)"` como proceso hijo. El schema de `stream-json` **no está publicado** por Anthropic (confirmado con el agente `claude-code-guide` y con doc oficial) — se verificó a mano corriendo `claude -p` real dos veces (una sin tools, una forzando un `Read`) y el parser (`ClaudeCodeAgentRunner.ParseLine`) está escrito contra ese schema empírico: eventos `system/init` (session_id), `assistant` (bloques `text`/`tool_use`), `user` (bloques `tool_result`, `content` puede ser string u array), y la línea final `type:"result"` (`is_error`, `result`, `total_cost_usd`, `stop_reason`). En Windows `claude` es un `.exe` nativo (a diferencia de `npx`), no hace falta el wrapper `cmd.exe`. Catálogo de workspaces (`Workspaces:Repositories`) seedeado sólo con `iaconector` — el modelo elige por nombre, nunca por path. `run_agent_task` siempre pasa por la política `ask` (defensa en profundidad: aunque la config diga `allow`, el código lo fuerza a `ask` igual — un `deny` explícito sí se respeta). Resultado que vuelve al modelo: resumen JSON (texto final + archivos tocados vía bloques Edit/Write + costo), nunca el log completo. `continue_session` soportado vía un tracker en memoria (channel+conversación+repo → session_id, TTL 2hs) para `--resume`. Compila limpio, 11/11 tests, arranque en limpio ok. **Costo real observado en las pruebas de verificación del schema**: ~US$0.39 y ~US$0.18 por dos llamadas triviales (`claude -p` con contexto opus 1M + cache_creation) — cada tarea real del bot va a tener un costo no trivial, no es gratis. **Falta probar de punta a punta desde Telegram**: pedir una tarea real en el repo `iaconector`, aceptar el botón de aprobación, y confirmar que el resultado + archivos tocados llegan bien al chat |
| IAC-100 | Auditoría persistida de decisiones de tool-policy | P1 | ✅ | Tabla `tool_execution_audits`: tool, argumentos (resumidos), decisión de política (allow/ask/deny), resultado de la aprobación (approved/rejected/timed_out/unavailable), si fue error, resultado resumido. Se graba en un `finally` de `ExecuteGatedToolAsync` — best-effort, un fallo al auditar no tumba la tool call. Antes de esto, preguntar por botón no dejaba ningún rastro salvo el texto editado del mensaje de Telegram (no auditable). Migración `AddToolAuditAndAgentMode` |
| IAC-101 | **Modo agente**: `/agente on|off`, todo mensaje pasa a Claude Code local | P1 | 🔨 | Nueva tabla `agent_mode_states` (por canal+conversación: prendido/apagado + session_id de Claude Code para `--resume`). Sólo el owner puede prenderlo/apagarlo — esa es la aprobación real, adentro no se re-pregunta por cada acción (`--permission-mode bypassPermissions`, configurable). Corre en `AgentMode:DefaultWorkingDirectory` (hoy `C:\Users\<usuario>`) — el límite real es el sandbox de directorio propio de Claude Code, verificado a mano (ver `03-CLAUDE-LOCAL-Y-MCP.md`). Reutiliza `ILocalAgentRunner`/`ClaudeCodeAgentRunner` de la Fase 4, con un `PermissionMode` distinto por request (nuevo campo en `AgentTaskRequest`). Cada turno también queda en `tool_execution_audits` (`tool_name=agent_mode_message`). Compila limpio, 11/11 tests, arranque en limpio ok. **Falta probar de punta a punta**: `/agente on`, mandar un pedido real (crear un archivo, listar una carpeta fuera de IA-test), confirmar que responde y que `/agente off` corta la continuidad |
