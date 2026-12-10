# Arquitectura objetivo — Claude con acceso a mi máquina, desde el celular

> Agosto 2026. Documento de diseño: describe **a dónde vamos**, no lo que existe hoy.
> Estado actual real: [`../PRODUCTO.md`](../PRODUCTO.md). Plan de ejecución: [`01-PLAN-AGENTE-LOCAL-MCP.md`](01-PLAN-AGENTE-LOCAL-MCP.md).

---

## 1. El objetivo, dicho con precisión

> "Desde el bot de Telegram en el celular le pido a Claude que haga algo, y Claude lo hace **en mi máquina**, usando todas sus herramientas y los MCP que yo tenga conectados (Google, Linear, etc.), como si fuera Claude Code."

Eso son **tres capacidades distintas** que hoy solemos mezclar en una sola frase. Separarlas es lo que hace que el plan sea ejecutable:

| # | Capacidad | Qué significa técnicamente | Se resuelve con |
|---|-----------|----------------------------|-----------------|
| **A** | "Claude con herramientas de terceros" | Claude puede llamar tools de servidores MCP **remotos** (Linear, Google, Notion…) | **MCP connector** de la API de Anthropic (`mcp_servers` + `mcp_toolset`, beta `mcp-client-2025-11-20`). La conexión la hace Anthropic desde su lado. Fase 2. |
| **B** | "Claude habla con MCP locales de mi máquina" | Servidores MCP **stdio** que corren en tu PC (filesystem, git, DB local, un MCP tuyo) | **Host MCP local dentro de IAConector**: cliente JSON-RPC sobre stdio, las tools se inyectan en el mismo tool-loop. El MCP connector de Anthropic **no puede** hacer esto: Anthropic no ve tu `localhost`. Fase 3. |
| **C** | "Claude trabaja en mis repos como Claude Code" | Leer/editar archivos, correr `dotnet build`, `git`, iterar hasta que compile | **Worker de agente local** = Claude Code en modo headless / Claude Agent SDK como proceso hijo. No se reimplementa un agente de coding en C#. Fase 4. |

La confusión típica es creer que (A) resuelve (B) y (C). No: el MCP connector corre en la infraestructura de Anthropic y sólo alcanza URLs públicas. Todo lo que toque tu disco tiene que ejecutarse **en un proceso tuyo, en tu máquina**.

---

## 2. Diagrama objetivo

```mermaid
flowchart TB
    subgraph Movil["📱 Celular"]
        TG[Telegram]
    end

    subgraph Maquina["💻 Tu máquina (Windows, detrás de NAT)"]
        subgraph API["IAConector.Api — Gateway + Orquestador"]
            POLL[TelegramPollingHostedService<br/>long-poll saliente]
            AUTH[Allowlist + rate limit + sesión]
            QUEUE[(agent_jobs<br/>cola durable)]
            ORCH[AgentOrchestrator<br/>tool-loop + streaming]
            APPROVE[ApprovalGate<br/>botones inline]
        end

        MCPHOST[McpLocalHost<br/>stdio JSON-RPC]
        MCPFS[(mcp-filesystem)]
        MCPGIT[(mcp-git)]
        WORKER[LocalAgentWorker<br/>claude -p --output-format stream-json]
        REPOS[(Tus repos<br/>workspace root)]
        DB[(PostgreSQL<br/>sesiones + auditoría)]
    end

    subgraph Nube["☁️"]
        CLAUDE[Anthropic Messages API<br/>claude-opus-5]
        MCPREMOTE[MCP remotos<br/>Linear · Google · Notion]
    end

    TG <-->|polling saliente| POLL
    POLL --> AUTH --> QUEUE --> ORCH
    ORCH <-->|tool_use / tool_result| CLAUDE
    CLAUDE <-.->|mcp_servers<br/>server-side| MCPREMOTE
    ORCH <--> MCPHOST
    MCPHOST <--> MCPFS & MCPGIT
    ORCH --> WORKER --> REPOS
    ORCH --> APPROVE --> TG
    ORCH --> DB
```

---

## 3. Las 5 decisiones que mandan

### D1 — El proceso vive en tu máquina, no en la nube

Hoy funciona porque `Telegram:UsePolling=true`: el proceso hace long-poll **saliente** a `api.telegram.org`. No hace falta IP pública, ni ngrok, ni abrir puertos en el router. **Esa propiedad es la que hace viable todo el resto**, y hay que conservarla: cualquier diseño que exija exponer IAConector a internet para que el celular lo alcance es un downgrade de seguridad y de operación.

Si algún día querés que el bot siga vivo con la máquina apagada, la evolución **no** es exponer el puerto: es partir en `gateway` (nube, recibe Telegram) + `worker` (tu máquina, se conecta con WebSocket saliente al gateway). Eso es el patrón "connector remote". Queda como Fase 5, opcional.

### D2 — No reimplementamos un agente de coding en C#

Claude Code / el **Claude Agent SDK** ya son el harness: Read/Write/Edit/Bash/Glob/Grep, subagentes, permisos, compactación de contexto, sesiones. Están en TypeScript y Python — **no hay binding C#**. Reimplementar eso sobre `ClaudeClient.cs` son meses y siempre va atrás.

Decisión: IAConector es **gateway y orquestador** (canal, identidad, sesión, cola, aprobación, auditoría, costo) y **delega** el trabajo de código a un proceso worker que corre Claude Code headless. El worker es un detalle de implementación detrás de una interfaz (`ILocalAgentRunner`), así que se puede cambiar después sin tocar el resto.

### D3 — Tres orígenes de tools, un solo tool-loop

Claude no necesita saber de dónde viene cada tool. El orquestador arma **un** arreglo de tools por turno:

| Origen | Cómo se declara | Quién ejecuta |
|--------|-----------------|---------------|
| Tools nativas del connector (`send_local_document`, `run_agent_task`, `ask_user`…) | `tools[]` normal | IAConector |
| MCP **remoto** | `mcp_servers[]` + `{type:"mcp_toolset", mcp_server_name}` | Anthropic (server-side) |
| MCP **local** (stdio) | `tools[]` con nombre prefijado `mcp__<server>__<tool>` | `McpLocalHost` en tu máquina |

Las de MCP remoto **no vuelven** al connector: Anthropic las resuelve y devuelve el resultado en la misma respuesta. Las otras dos sí pasan por el `executeToolAsync` que ya existe en `CompleteWithToolsAsync`.

### D4 — Ninguna acción destructiva sin gate humano

Darle `bash` y escritura de archivos a un bot que cualquiera puede encontrar buscando `@conection_ia_bot` en Telegram es un RCE con UI. El gate es obligatorio y tiene tres capas:

1. **Identidad**: allowlist de `telegram_user_id`. Sin esto nada más importa (hoy `ProcessAllPrivateChats: true` = cualquiera).
2. **Política por tool**: `allow` / `ask` / `deny` configurable. Lectura → `allow`; escritura, `bash`, `git push`, borrado → `ask`.
3. **Confinamiento**: todo path se resuelve a canónico y se valida contra un *workspace root*; fuera de ahí, rechazo. Igual que el `ILocalKnowledgeStore` actual, pero para escritura.

Detalle en [`RIESGOS-SEGURIDAD.md`](RIESGOS-SEGURIDAD.md).

### D5 — El turno pasa a durar minutos, no segundos

Un turno agéntico con `effort: xhigh` puede correr **muchos minutos** y decenas de tool calls. Eso rompe tres supuestos del código actual:

- `Task.Run` fire-and-forget (`ChatWebhookBackgroundProcessor`) → si el proceso muere, el trabajo se pierde en silencio → **cola durable en DB**.
- Una sola respuesta de texto al final → **streaming**: `sendChatAction: typing`, mensaje de progreso que se va editando con `editMessageText`, y el resultado final aparte.
- `MaxTokens = 4096` y `maxToolRounds = 6` → insuficientes; a `xhigh` hay que dar `max_tokens` ≥ 64000 y rondas altas con presupuesto de tokens.

---

## 4. Piezas nuevas (mapa de proyectos)

| Proyecto | Qué se agrega | Fase |
|----------|---------------|------|
| `IAConector.Abstractions` | `Agents/` (`IAgentSessionStore`, `ILocalAgentRunner`, `IToolPolicy`, `IApprovalGate`), `Mcp/` (`IMcpClient`, `McpToolDescriptor`) | 1–4 |
| `IAConector.Domain` | `AgentSession`, `AgentJob`, `AgentToolCall`, `ApprovalRequest`, `McpServerConfig` | 1 |
| `IAConector.Application` | `Modules/Agent/` (`AgentOrchestrator`, `AgentJobManager`, `ToolRegistry`, `ApprovalService`) | 1–4 |
| `IAConector.Infra.Anthropic` | Reescritura de `ClaudeClient`: mensajes multi-turno, streaming SSE, `mcp_servers`, prompt caching, `thinking`, `effort` | 1–2 |
| **`IAConector.Infra.Mcp`** *(nuevo)* | Cliente MCP: transporte stdio + HTTP, handshake `initialize`, `tools/list`, `tools/call` | 3 |
| **`IAConector.Infra.ClaudeCode`** *(nuevo)* | `ClaudeCodeRunner : ILocalAgentRunner` — lanza el CLI headless, parsea `stream-json`, mapea a eventos | 4 |
| `IAConector.Infra.Telegram` | `editMessageText`, `sendChatAction`, teclados inline (`reply_markup`), parseo de `callback_query` | 1 |
| `IAConector.Infra.EntityFramework` | Tablas + migraciones de lo anterior | 1 |

---

## 5. Configuración de Claude (lo que hay que cambiar sí o sí)

| Hoy | Objetivo | Por qué |
|-----|----------|---------|
| `Model: claude-sonnet-5` | `claude-opus-5` para tareas agénticas (Sonnet 5 queda para chat barato) | Opus 5 es el fuerte en coding agéntico y long-horizon; mismo precio que Opus 4.8 ($5/$25 por MTok) |
| Sin `output_config` | `{"effort": "xhigh"}` en tareas de código, `"low"/"medium"` en chat | En Opus 5 `low`/`medium` rinden mucho más de lo esperado: es la palanca principal de costo/latencia |
| Sin `thinking` | No mandar nada (en Opus 5 el thinking está **on por defecto**) | Ojo: eso significa que `max_tokens` ahora acota *thinking + texto*. Subirlo o truncás respuestas |
| Sin `cache_control` | Breakpoint al final del system prompt + tools | El system prompt y el catálogo de tools se repiten en cada turno; el mínimo cacheable en Opus 5 son 512 tokens |
| `max_tokens: 4096` | 64000 en tareas agénticas, con streaming | Requisito a `xhigh`/`max`; sin streaming, las requests grandes chocan con timeouts HTTP |
| Sin manejo de `stop_reason` | Manejar `refusal` **antes** de leer `content[0]`, y `pause_turn` | Opus 5 tiene clasificadores de ciberseguridad que pueden declinar; leer `content[0].text` a ciegas revienta |
| Sin fallback | `fallbacks: "default"` + beta `server-side-fallback-2026-07-01` | Un rechazo de categoría cyber se reintenta solo en Opus 4.8, en la misma llamada |

Estos cambios están desglosados como tareas en el backlog (`IAC-20` a `IAC-26`).

---

## 6. Lo que NO vamos a hacer (y por qué)

| Idea | Por qué no |
|------|------------|
| Usar **Managed Agents** (agentes hosteados por Anthropic) para esto | El sandbox lo hostea Anthropic, no es tu máquina. Sirve para tareas de nube/CI, no para "trabajá en mi repo local". Podría sumarse después para jobs programados. |
| Exponer IAConector a internet con webhook público | Rompe D1: hoy el polling saliente ya resuelve el NAT y no abre superficie de ataque. |
| Escribir un cliente MCP "completo" desde cero | Sólo necesitamos `initialize` + `tools/list` + `tools/call` + notificaciones. Prompts y resources del protocolo MCP quedan fuera del alcance inicial. |
| Reimplementar Read/Write/Edit/Bash en C# | D2. |
| Meter la KB / índice vectorial ahora | Ortogonal. El `ILocalKnowledgeStore` actual alcanza; si hace falta búsqueda seria, se expone como un MCP local y no toca el core. |
