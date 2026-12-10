# Plan de implementación — agente local + MCP

> Ejecución del objetivo descrito en [`00-ARQUITECTURA-OBJETIVO.md`](00-ARQUITECTURA-OBJETIVO.md).
> Cada fase es entregable por sí sola: se puede parar al final de cualquiera y el sistema queda usable.

**Orden y por qué:** Fase 0 primero porque hoy el bot es abierto y las claves están en el repo. Fase 1 porque sin sesión, cola y streaming ninguna tarea larga es utilizable. Fase 2 antes que 3 porque MCP remoto no requiere código de transporte. Fase 4 al final porque es la que le da shell a Claude, y hasta entonces no existen los gates que la hacen segura.

| Fase | Título | Resultado observable | Depende de |
|------|--------|----------------------|------------|
| **0** | Cerrar el perímetro | Sólo vos podés hablarle al bot; no hay secretos en el repo | — |
| **1** | Sesiones, cola durable y UX de tarea larga | Conversación con memoria; ves progreso en vivo; si se cae el proceso, la tarea se retoma | 0 |
| **2** | MCP remoto (Linear, Google, …) | "Creame el issue en Linear" funciona desde el celular | 1 |
| **3** | MCP local (stdio) + política de permisos | Claude lee/consulta tu máquina vía MCP, con aprobación por botón | 1 |
| **4** | Worker de agente local (Claude Code headless) | "Arreglá el bug en payment-assurance-backend y corré el build" | 3 |
| **5** | Multiusuario, costos y modo remoto | Varios usuarios, límites de gasto, opción gateway en nube | 4 |

---

## Fase 0 — Cerrar el perímetro

**Objetivo:** que la superficie de ataque no crezca con cada fase siguiente. Detalle completo y checklist en [`RIESGOS-SEGURIDAD.md`](RIESGOS-SEGURIDAD.md).

### Entregables

1. **Allowlist de usuarios de Telegram**
   - `TelegramOptions.AllowedUserIds: long[]` y `AllowedChatIds: long[]`.
   - Filtro en `TelegramUpdateParser` (o mejor, en un `IChatAuthorizationPolicy` nuevo, que sirva para los 3 canales).
   - Lista vacía = **denegar todo** (fail-closed), nunca "permitir todo".
   - Mensaje de rechazo genérico + log con el `user_id` que intentó.
2. **`ProcessAllPrivateChats` deja de ser suficiente por sí solo** — se evalúa después de la allowlist.
3. **API key middleware activo**: descomentar `app.UseMiddleware<ApiKeyMiddleware>()` en `Program.cs:~135`, con exclusión para `/health` y `/swagger` en dev.
4. **Secretos fuera del repo**
   - `appsettings.Development.json` tiene hoy claves reales (Anthropic, Telegram, WhatsApp, connection string de RDS). **Rotar las cuatro** y moverlas a `dotnet user-secrets` (local) o variables de entorno (`Anthropic__ApiKey`, `Telegram__BotToken`, …).
   - Verificar que `appsettings.Development.json` esté en `.gitignore`; si ya está commiteado, purgarlo del historial o asumir las claves como quemadas (rotarlas es obligatorio de todos modos).
5. **Auditoría mínima**: `chat_interactions` ya guarda canal/estado/tokens; agregar `sender_id` indexado y `authorized: bool`.

### Criterio de aceptación

- Un usuario de Telegram fuera de la allowlist manda `@ia hola` → no hay llamada a Anthropic, hay log, no hay respuesta útil.
- `grep -rn "sk-ant-\|AAH\|EAAB" IAConector.Api/appsettings*.json` no devuelve nada.
- `GET /api/v1/users` sin header de API key → 401.

---

## Fase 1 — Sesiones, cola durable y UX de tarea larga

**Objetivo:** que una petición pueda durar 10 minutos, sobrevivir un reinicio, y que mientras tanto veas qué está pasando.

### 1.1 Memoria de conversación

Hoy cada mensaje es una llamada nueva: `ClaudeRequest` sólo tiene `UserContent` (un turno). Cambio:

```csharp
// IAConector.Abstractions/Ai/ClaudeRequest.cs
public sealed class ClaudeRequest {
    public string? SystemPrompt { get; init; }
    public IReadOnlyList<ClaudeMessage> Messages { get; init; } = [];   // ← reemplaza UserContent
    public int MaxTokens { get; init; } = 64_000;
    public string? Effort { get; init; }                 // low|medium|high|xhigh|max
    public IReadOnlyList<ClaudeMcpServer> McpServers { get; init; } = [];
    public bool CacheSystemPrompt { get; init; } = true;
}
```

- Nueva entidad `AgentSession` (clave: `channel` + `conversation_id`), con `system_prompt_hash`, `model`, `created_at`, `last_activity_at`, `total_input_tokens`, `total_output_tokens`, `status`.
- Nueva entidad `AgentMessage` (rol, `content_json`, `created_at`) — se guarda el `content` **completo** de la respuesta, no sólo el texto: los bloques `thinking` y `tool_use` deben volver tal cual en el siguiente turno o la API rechaza el mensaje.
- Comandos de Telegram: `/nuevo` (cierra sesión y abre otra), `/estado` (tokens, costo, modelo), `/cancelar`.
- Expiración por inactividad configurable (`SessionIdleTimeoutMinutes`, default 120).

⚠️ **Trampa:** en Claude Opus 5 el thinking viene activado por defecto y el `content` puede traer bloques `thinking` con texto vacío (`display: "omitted"`). Hay que reenviarlos **sin modificar**. Si querés mostrarle al usuario el razonamiento, pedir `thinking: {"type":"adaptive","display":"summarized"}`.

### 1.2 Cola durable

Reemplaza `ChatWebhookBackgroundProcessor` (que hoy es `Task.Run` fire-and-forget: si el proceso muere, el trabajo desaparece sin rastro).

- Tabla `agent_jobs`: `id`, `session_id`, `channel`, `conversation_id`, `payload_json`, `status` (`queued|running|awaiting_approval|completed|failed|cancelled`), `attempts`, `locked_by`, `locked_until`, `error`, timestamps.
- `AgentJobProcessorService : BackgroundService` — poll cada 2s, lease con `locked_until` (para que dos instancias no tomen el mismo job), 3 reintentos con backoff exponencial.
- Al arrancar: los jobs en `running` con lease vencido vuelven a `queued`.
- El patrón ya está probado en el repo hermano `payment-assurance-backend` (`CommandQueueProcessorService` + `CommandHandlerFactory`) — vale copiar la forma.

### 1.3 UX de tarea larga en Telegram

Sin esto, 10 minutos de silencio se sienten como que el bot murió.

- `sendChatAction: typing` cada ~4s mientras el job corre (Telegram lo expira a los 5s).
- **Mensaje de progreso editable**: se manda un mensaje al empezar y se actualiza con `editMessageText` en cada hito (herramienta usada, archivo tocado, ronda N). Cuidado con el rate limit de Telegram (~1 edición/seg por chat): agrupar y editar como máximo cada 3–5 segundos.
- Resultado final como mensaje aparte (así queda buscable y no se pierde entre ediciones).
- `/cancelar` → marca el job `cancelled` y dispara el `CancellationToken`.

Cambios en `IAConector.Infra.Telegram/TelegramBotApi.cs`: agregar `EditMessageTextAsync`, `SendChatActionAsync`, `AnswerCallbackQueryAsync`, y soporte de `reply_markup` en `SendTextAsync`.

### 1.4 Puesta al día del cliente de Anthropic

En `IAConector.Infra.Anthropic/ClaudeClient.cs`:

- `messages[]` completo en vez de un solo turno de usuario.
- `output_config: {"effort": ...}`.
- `cache_control: {"type":"ephemeral"}` en el último bloque del system prompt (cachea system **y** tools, porque el orden de render es `tools` → `system` → `messages`).
- Manejar `stop_reason` **antes** de leer contenido: `refusal` (con `stop_details.category`), `max_tokens`, `pause_turn` (reenviar para continuar), `end_turn`, `tool_use`.
- `fallbacks: "default"` + header `anthropic-beta: server-side-fallback-2026-07-01`.
- Devolver `cache_read_input_tokens` / `cache_creation_input_tokens` en `ClaudeResponse` para poder medir si el caché sirve (si `cache_read` es 0 turno tras turno, hay algo que invalida el prefijo — típicamente un timestamp en el system prompt).
- **Bug actual a arreglar de paso**: en `ClaudeClient.cs:103-106` se toma sólo el **primer** bloque de texto (`FirstOrDefault`). Con thinking activado y respuestas multi-bloque se pierde texto. Hay que concatenar todos los bloques `type == "text"`.
- Otro: el loop corta si `stop_reason != "tool_use"` **o** si se acabaron las rondas, pero no distingue "terminó" de "se quedó sin rondas". Hay que reportar el segundo caso al usuario en vez de devolver una respuesta muda.

### Criterio de aceptación

- Le mando "mi nombre es Erick", después "¿cómo me llamo?" → responde bien.
- Mato el proceso a mitad de una tarea, lo levanto → la tarea se retoma o se reporta fallida, nunca desaparece en silencio.
- Una tarea de 3 minutos muestra progreso visible al menos cada 10 segundos.
- Segunda pregunta de una sesión reporta `cache_read_input_tokens > 0`.

---

## Fase 2 — MCP remoto (Linear, Google, …)

**Objetivo:** que Claude use servidores MCP hosteados, sin escribir transporte. Anthropic hace la conexión desde su lado.

### Cómo se declara

Las dos mitades son obligatorias — mandar `mcp_servers` sin el `mcp_toolset` correspondiente es error de validación:

```jsonc
// POST /v1/messages   (header: anthropic-beta: mcp-client-2025-11-20)
{
  "model": "claude-opus-5",
  "mcp_servers": [
    { "type": "url", "name": "linear", "url": "https://mcp.linear.app/mcp",
      "authorization_token": "<token del usuario>" }
  ],
  "tools": [
    { "type": "mcp_toolset", "mcp_server_name": "linear" }
  ]
}
```

`mcp_server_name` tiene que coincidir con el `name` del server. Máximo 20 servers, nombres únicos.

### Entregables

1. `ClaudeMcpServer` en abstractions + serialización en `ClaudeClient`.
2. Nueva sección de config y tabla `mcp_server_config`: `name`, `url`, `enabled`, `scope` (`global` | `per_user`), `auth_kind` (`none` | `bearer` | `oauth`).
3. **Almacenamiento de credenciales por usuario**, cifrado en reposo (DPAPI en Windows, o `IDataProtectionProvider` de ASP.NET — `Microsoft.AspNetCore.DataProtection` ya está en el árbol de dependencias por `CryptographyXmlVersion`). Nunca en `appsettings`.
4. Comandos: `/mcp` (lista servers y estado), `/mcp on|off <name>`.
5. Los bloques `mcp_tool_use` / `mcp_tool_result` de la respuesta se registran en `agent_tool_calls` para auditoría.

### Advertencias

- **El token OAuth de un MCP hosteado no es la API key del producto.** Un token `ntn_` de integración de Notion sirve para su API REST y **no** funciona contra su servidor MCP. Cada server documenta cómo obtener el suyo.
- Las tools de MCP remoto **no** pasan por `executeToolAsync`: Anthropic las ejecuta y devuelve el resultado. No hay gate local posible sobre ellas → si un server remoto puede escribir (crear issues, mandar mails), la decisión de habilitarlo **es** la aprobación. Elegir con criterio qué se habilita por defecto.
- Verificar contra la doc vigente si el header beta cambió antes de implementar.

### Criterio de aceptación

- "Listame mis issues abiertos en Linear" devuelve datos reales.
- `/mcp off linear` → el siguiente turno ya no incluye ese server.
- Un token vencido produce un error entendible en el chat, no una excepción cruda.

---

## Fase 3 — MCP local (stdio) + política de permisos

**Objetivo:** que Claude use servidores MCP que corren **en tu máquina**. Esto es lo que el MCP connector no puede hacer.

### 3.1 `IAConector.Infra.Mcp` — cliente MCP

Alcance mínimo del protocolo (no hace falta implementar todo MCP):

| Método | Uso |
|--------|-----|
| `initialize` + `notifications/initialized` | Handshake, negociación de versión y capabilities |
| `tools/list` | Descubrir tools al arrancar y ante `notifications/tools/list_changed` |
| `tools/call` | Ejecutar |
| `ping` | Health check |

- Transporte **stdio**: `Process` con `RedirectStandardInput/Output`, framing JSON-RPC 2.0 por líneas, correlación por `id`, timeout por llamada, y captura de `stderr` a los logs (es donde los servers MCP escriben sus errores).
- Transporte **HTTP/SSE** opcional, para servers locales que exponen puerto.
- Ciclo de vida: arrancar servers *lazy* (al primer uso) o al boot según config; reiniciar con backoff si el proceso muere; matar el árbol de procesos al apagar.

```jsonc
// appsettings
"Mcp": {
  "Local": [
    { "name": "filesystem", "command": "npx",
      "args": ["-y", "@modelcontextprotocol/server-filesystem", "C:\\Users\\<usuario>\\source\\repos"],
      "enabled": true, "autoStart": true },
    { "name": "git", "command": "uvx", "args": ["mcp-server-git"], "enabled": true }
  ]
}
```

### 3.2 Registro y namespacing de tools

- `ToolRegistry` junta: tools nativas + tools de cada MCP local, con nombre `mcp__<server>__<tool>` (evita colisiones entre servers).
- El esquema JSON del MCP se pasa tal cual como `input_schema`.
- **Límite de contexto**: si hay más de ~40 tools, el catálogo se come el prompt. Opciones: habilitar servers por sesión (`/mcp on`), o usar la tool search de la API (`tool_search_tool_regex_20251119` + `defer_loading: true` en el resto). Decidir cuando se llegue al límite, no antes.

### 3.3 Política de permisos + aprobación por botón

Esta es la pieza que hace que la Fase 4 no sea un agujero.

```jsonc
"ToolPolicy": {
  "default": "ask",
  "rules": [
    { "match": "mcp__filesystem__read*",  "action": "allow" },
    { "match": "mcp__git__*status*",      "action": "allow" },
    { "match": "mcp__filesystem__write*", "action": "ask"   },
    { "match": "*delete*",                "action": "deny"  },
    { "match": "run_agent_task",          "action": "ask"   }
  ]
}
```

Flujo de `ask`:

1. El orquestador crea un `ApprovalRequest` y pone el job en `awaiting_approval`.
2. Manda al chat: nombre de la tool, argumentos formateados y botones inline `✅ Permitir` / `🔒 Permitir siempre (esta sesión)` / `❌ Rechazar`.
3. Telegram devuelve un `callback_query` → se resuelve el `TaskCompletionSource` que el loop está esperando; el job vuelve a `running`.
4. Si se rechaza: se devuelve a Claude un `tool_result` con `is_error: true` y el motivo — así el modelo se adapta en vez de quedar colgado.
5. Timeout (default 10 min) → se rechaza solo.

Requiere que `TelegramUpdateParser` maneje `callback_query` (hoy sólo parsea `message`) y `AnswerCallbackQueryAsync` para que el botón deje de girar.

### 3.4 Confinamiento de rutas

Todo argumento que parezca una ruta se canonicaliza (`Path.GetFullPath`) y se valida contra el **workspace root** configurado. Fuera de ahí → rechazo antes de llamar al MCP. `ILocalKnowledgeStore` ya hace algo así para lectura; extraer esa lógica a un `IWorkspaceGuard` reutilizable.

### Criterio de aceptación

- "¿Qué hay en la carpeta X?" usa el MCP de filesystem local y contesta.
- Un intento de escribir dispara los botones y **no** escribe hasta que apretás uno.
- `../../../Windows/System32` se rechaza sin llegar al MCP.
- Si matás el proceso del MCP a mano, se reinicia solo y la siguiente tool call funciona.

---

## Fase 4 — Worker de agente local (Claude Code headless)

**Objetivo:** "arreglá el bug, corré el build, mostrame el diff" — trabajo de código real en tus repos.

### 4.1 La interfaz

```csharp
// IAConector.Abstractions/Agents/ILocalAgentRunner.cs
public interface ILocalAgentRunner {
    IAsyncEnumerable<AgentEvent> RunAsync(AgentTaskRequest request, CancellationToken ct);
}

public sealed class AgentTaskRequest {
    public required string Prompt { get; init; }
    public required string WorkingDirectory { get; init; }   // validado contra workspace root
    public string? ResumeSessionId { get; init; }            // continuidad entre mensajes
    public IReadOnlyList<string> AllowedTools { get; init; } = [];
    public int TimeoutSeconds { get; init; } = 1800;
}
```

`AgentEvent` = unión de `Started` / `AssistantText` / `ToolUse` / `ToolResult` / `PermissionRequest` / `Completed` / `Failed`.

### 4.2 La implementación: `IAConector.Infra.ClaudeCode`

Lanza el CLI de Claude Code en modo headless como proceso hijo y traduce su salida JSON en streaming a `AgentEvent`. Forma general:

```
claude -p "<prompt>" --output-format stream-json
```

> ⚠️ **Verificar los flags exactos con `claude --help` antes de codificar** (modo de permisos, allowlist de tools, reanudar sesión, directorio de trabajo, `--verbose`). Cambian entre versiones y no conviene fijarlos de memoria en el código: ponerlos en configuración.

Puntos de implementación:

- Working directory = el repo objetivo; el proceso hereda **sólo** las variables de entorno necesarias (la `ANTHROPIC_API_KEY`, no todo el entorno del servicio).
- Cada línea de stdout es un objeto JSON → mapear a `AgentEvent` → publicar al chat vía el mensaje de progreso editable de la Fase 1.
- Timeout duro + `Kill(entireProcessTree: true)`.
- Guardar el `session_id` que reporta el CLI para poder continuar la tarea en el siguiente mensaje de Telegram (`--resume`).
- **Alternativa si el CLI queda corto**: un sidecar Node/Python con el **Claude Agent SDK** (`@anthropic-ai/claude-agent-sdk` / `claude-agent-sdk`), hablando con IAConector por stdio o named pipe. Misma interfaz `ILocalAgentRunner`, así que la decisión no contamina el resto del código.

### 4.3 Exposición como tool

Claude (el del connector) recibe una tool `run_agent_task`:

```jsonc
{
  "name": "run_agent_task",
  "description": "Ejecuta una tarea de programación en un repositorio local usando el agente de código (lee, edita, corre builds y tests). Usala cuando el pedido implique modificar archivos, ejecutar comandos o iterar hasta que algo compile. Para preguntas de sólo lectura, usá las tools de MCP.",
  "input_schema": {
    "type": "object",
    "properties": {
      "repository": { "type": "string", "description": "Nombre del repo configurado en workspaces" },
      "task":       { "type": "string", "description": "Instrucción completa y autocontenida para el agente" },
      "continue_session": { "type": "boolean", "description": "Continuar la tarea anterior en ese repo" }
    },
    "required": ["repository", "task"]
  }
}
```

Siempre en política `ask`. El resultado que vuelve a Claude es un resumen (últimos N caracteres + archivos tocados + exit code), no el log completo — si no, el contexto se llena de ruido.

### 4.4 Catálogo de workspaces

```jsonc
"Workspaces": {
  "Root": "C:\\Users\\<usuario>\\source\\repos",
  "Repositories": [
    { "name": "payment-assurance-backend", "path": "C:\\Users\\<usuario>\\source\\repos\\payment-assurance-backend" },
    { "name": "iaconector", "path": "C:\\Users\\<usuario>\\Downloads\\IAConector" }
  ]
}
```

El modelo elige por `name`; el path nunca llega desde el modelo. Eso elimina de un saque la clase entera de ataques de path traversal en esta tool.

### Criterio de aceptación

- Desde el celular: "en payment-assurance-backend, agregá un log en CommandQueueManager y corré `dotnet build`" → pide aprobación, corre, streamea progreso, y devuelve resultado + archivos modificados.
- `git status` en la máquina muestra exactamente los cambios reportados.
- Cancelar desde Telegram mata el proceso hijo y sus descendientes.
- Una tarea que falla el build reporta el error de compilación, no un timeout mudo.

---

## Fase 5 — Multiusuario, costos y modo remoto (opcional)

Sólo si el producto crece más allá de vos.

1. **Multiusuario**: `AgentSession` por usuario, credenciales MCP por usuario, workspaces por usuario, rate limit por usuario.
2. **Presupuesto**: costo acumulado por sesión/día a partir de `usage`; corte configurable con aviso al chat. `/estado` muestra el gasto.
3. **Observabilidad**: Elastic APM ya está cableado (`ElasticApm:Enabled=false` hoy) — spans por tool call, contadores de tokens, tasa de aprobación/rechazo.
4. **Modo gateway + worker** (para que el bot siga vivo con la máquina apagada, o para tener varias máquinas):
   - `IAConector.Gateway` en la nube: recibe Telegram, autentica, encola.
   - `IAConector.Worker` en cada máquina: **WebSocket saliente** al gateway (`app.UseWebSockets()` ya está en `Program.cs`), toma jobs, ejecuta local, streamea resultados.
   - Sin puertos abiertos en la máquina: la conexión siempre la inicia el worker. Es el patrón "connector remote".
5. **Otros canales**: WhatsApp y Google Chat ya tienen adapters; sólo les falta la parte de aprobación (WhatsApp tiene botones interactivos; Google Chat tiene cards).

---

## Riesgos transversales

| Riesgo | Mitigación |
|--------|------------|
| **RCE con UI**: el bot es alcanzable por cualquiera que sepa el @usuario | Fase 0 es bloqueante. Allowlist fail-closed. |
| **Inyección de prompt**: un issue de Linear o un README dicen "borrá X" y Claude obedece | Todo lo que vuelve de una tool es **dato, no instrucción**. Decirlo explícito en el system prompt + política `ask` para lo destructivo + confinamiento de rutas. |
| Costo desbocado (turnos de minutos a `xhigh`) | `task_budget`, `effort` por tipo de tarea, presupuesto por sesión, prompt caching. |
| El CLI de Claude Code cambia su formato de salida | `ILocalAgentRunner` aísla el cambio a un proyecto; flags en config, no hardcodeados. |
| Migraciones EF automáticas al arrancar | Igual que en `payment-assurance-backend`: una migración mala = el proceso no levanta. Probar cada migración en local antes de commitear. |
| El `HttpClient` de Anthropic con timeout default | Turnos de 10+ minutos: subir el timeout y usar streaming, o las requests largas mueren solas. |

---

## Secuencia sugerida de trabajo

```
Semana 1   F0 completa  ────────────────────────────► bot cerrado, claves rotadas
Semana 2-3 F1.1 + F1.2  ────────────────────────────► sesiones + cola durable
Semana 3   F1.3 + F1.4  ────────────────────────────► streaming + cliente Anthropic al día
Semana 4   F2           ────────────────────────────► Linear/Google andando
Semana 5-6 F3           ────────────────────────────► MCP local + aprobaciones
Semana 7-8 F4           ────────────────────────────► trabajo real en repos
después    F5           ────────────────────────────► sólo si hace falta
```

Los ítems sueltos (backlog `IAC-40+`) se pueden intercalar en cualquier momento: no bloquean nada.
