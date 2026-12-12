# Arquitectura

IAConector es una API ASP.NET Core (.NET 10) que corre en el PC del usuario. Recibe mensajes de canales de chat,
decide si quien escribe tiene acceso, y los procesa con Claude: por la API de Anthropic (chat normal, con tools) o
con Claude Code CLI (modo agente). También observa las sesiones de herdr y las refleja en Telegram.

## Capas

El proyecto partió de una plantilla en capas con contratos compartidos (ports) y adaptadores intercambiables:

```
Api ──► Application ──► Domain
 │           └────────► IAConector.Abstractions (ports)
 └──► IAConector.Infra.* ──► IAConector.Abstractions + Domain
```

| Capa | Proyecto | Responsabilidad |
|------|----------|-----------------|
| Api | `IAConector.Api` | Composition root: DI, webhooks, callback OAuth y hosted services |
| Application | `IAConector.Application` | Casos de uso por módulo (`Modules/<Módulo>`): Managers, AppServices, opciones |
| Domain | `IAConector.Domain` | Entidades persistidas |
| Abstractions | `IAConector.Abstractions` | Interfaces (ports) que Application usa y la infraestructura implementa |
| Infra | `IAConector.Infra.*` | Adaptadores: base de datos, Claude, canales, herdr, MCP, voz, documentos |

Reglas:

1. **Application no referencia `IAConector.Infra.*`**: solo conoce interfaces de `IAConector.Abstractions`.
2. **Api es el único lugar que arma las dependencias** (`Program.cs` llama a cada `Add<Algo>()`).
3. Un adaptador nuevo es un proyecto `IAConector.Infra.<Tecnología>` que implementa un port y expone `Add<Tecnología>()`.

## Ports y adaptadores

| Port (IAConector.Abstractions) | Adaptador |
|----------------------------|-----------|
| `IUnitOfWork`, `IRepositoryAsync<T>`, stores de sesiones/temas/cola, retención | `IAConector.Infra.EntityFramework` (SQLite) |
| `IClaudeClient` | `IAConector.Infra.Anthropic` (Messages API) |
| `ILocalAgentRunner` | `IAConector.Infra.ClaudeCode` (ejecuta `claude -p`) |
| `IHerdrClient` | `IAConector.Infra.Herdr` (CLI de herdr) |
| `IChatInboundAdapter`, `IChatOutboundClient`, `IChatTopicGateway`, botones y aprobaciones | `IAConector.Infra.Telegram`, `IAConector.Infra.WhatsApp`, `IAConector.Infra.GoogleChat` |
| Transcripción de voz | `IAConector.Infra.OpenAi` |
| `IDocumentTextExtractor`, `ILocalKnowledgeStore`, `IMarkdownPdfRenderer` | `IAConector.Infra.Documents` (el PDF con Edge o Chrome sin interfaz) |
| Servidores MCP locales | `IAConector.Infra.Mcp` (stdio) |

## Flujo de un mensaje

```mermaid
sequenceDiagram
    participant Canal as Telegram / WhatsApp / Google Chat
    participant Api as IAConector.Api
    participant Acc as ChatAccess
    participant Cola as agent_jobs (SQLite)
    participant Proc as AgentJobProcessorService
    participant App as ChatAssistant
    participant Claude as Claude (API o Claude Code)

    Canal->>Api: Polling (Telegram) o webhook
    Api->>Acc: ¿Quién es y qué rol tiene?
    alt Comando (/ayuda, /sesiones, ...)
        Api-->>Canal: Respuesta directa
    else Mensaje para Claude
        Api->>Cola: Encola el turno
        Proc->>Cola: Toma el siguiente (uno por conversación a la vez)
        Proc->>App: Procesa el turno
        App->>Claude: Historial + adjuntos + tools permitidas
        Claude-->>App: Respuesta (y llamadas a tools)
        App-->>Canal: Respuesta, botones de aprobación si una tool lo pide
    end
```

- **La cola es durable**: si el proceso se cae a mitad de un turno, el trabajo sigue en `agent_jobs` y se retoma.
- **Concurrencia**: hasta `AgentJobProcessor:MaxConcurrency` turnos en paralelo, nunca dos de la misma conversación.
- **Política de tools**: antes de ejecutar una tool se consulta `ToolPolicy` (`allow`, `ask` con botones o `deny`),
  y cada ejecución queda en `tool_execution_audits`.

## Procesos en segundo plano

| Hosted service | Qué hace |
|----------------|----------|
| `TelegramPollingHostedService` | Long polling de Telegram (sin URL pública) |
| `AgentJobProcessorService` | Procesa la cola de turnos |
| `HerdrActivityWatcherService` | Cada ~5 s revisa herdr: sincroniza los temas del foro y pone el estado del agente como ícono de su tema; en el tema de cada sesión muestra con botones el permiso que pida (aunque nadie la haya delegado), reenvía desde el transcript los turnos escritos en la terminal, mantiene «escribiendo…» y un mensaje de avance en los turnos largos. Sin tema, avisa por privado cuando un agente termina o pide permiso |
| `HerdrDelegationWatcherService` | Sigue las tareas delegadas a una pestaña de herdr y devuelve el resultado al chat |

## Módulos de Application

| Módulo | Qué contiene |
|--------|--------------|
| `ChatAssistant` | Orquestación del turno, comandos del chat, conectores MCP en el turno |
| `ChatCommands` | Catálogo único de comandos (ayuda y menú de Telegram), comandos sobre una sesión (/si, /no, /k, /pantalla, /skills, /limpiar…) y apertura de sesiones con /nuevo |
| `Identity` | Identidades, roles, conversaciones permitidas, owners de bootstrap |
| `AgentMode` / `AgentSessions` | Modo agente (Claude Code) y sesiones por conversación |
| `HerdrSessions` | Lectura de pantallas, delegación, modo de permisos, avisos de actividad, botones «🔍 Pasos» y «📄 PDF» de cada turno (el callback lleva el id del transcript y su rango de bytes, sin guardar nada en la base) |
| `SessionTopics` | Sincronización herdr ↔ temas del foro de Telegram |
| `Mcp` | Servidores MCP remotos: alta desde config, OAuth, «hay que reconectarlo» |
| `ToolPolicy` / `ToolAudit` | Reglas de aprobación y auditoría de tools |
| `Workspaces` | Repositorios conocidos para el modo agente |

## Persistencia

- SQLite en un solo archivo (`Database:Path`, por defecto en la carpeta de datos del usuario), tablas y columnas en
  `snake_case` (`UseSnakeCaseNamingConvention()`), sin esquemas.
- **Migraciones automáticas al arrancar** (`MigrateAsync()`): el archivo y su carpeta se crean si no existen.
- Modo WAL y `busy_timeout`: SQLite admite un solo escritor a la vez; el que llega segundo espera su turno. La cola
  toma cada trabajo dentro de una transacción de escritura (`BEGIN IMMEDIATE`), así que dos workers nunca se llevan el
  mismo.
- SQLite guarda las fechas como texto en un formato fijo: ordenar y comparar por fecha funciona, y al leerlas vuelven
  marcadas como UTC.
- `DataRetentionService` borra cada hora el historial y la auditoría anteriores a `Retention:Days`, y las solicitudes
  de acceso sin aprobar de más de 30 días.
- Consultas con Ardalis.Specification sobre `IRepositoryAsync<T>`.
- Auditoría de fechas en UTC aplicada por el `DbContext` al guardar.

Tablas principales: `chat_identities`, `chat_principals`, `chat_conversations`, `chat_interactions`, `agent_jobs`,
`agent_sessions`, `agent_messages`, `session_topics`, `herdr_delegations` (instrucciones a sesiones de herdr en curso,
para retomarlas tras un reinicio; las terminadas se borran al día), `mcp_server_configs`, `tool_execution_audits`.

## Convenciones

| Elemento | Patrón |
|----------|--------|
| Lógica con reglas | `<Nombre>Manager` (`internal`, en Application) |
| Orquestación | `<Nombre>AppService` |
| Opciones | `<Sección>Options` con `SectionName`, enlazadas desde appsettings |
| JSON HTTP | `snake_case` |
| DI | Las clases terminadas en `Manager` o `AppService` se registran solas |

## Seguridad

- **Acceso al bot**: cerrado por defecto. Sin owners configurados no pasa nadie; los desconocidos quedan pendientes
  (máximo 20, se borran a los 30 días) y los owners los aprueban o bloquean con botones (`AccessButtons`, en memoria,
  con vencimiento y versión del estado de la persona) o con `/acceso`.
- **API HTTP**: solo los webhooks de los canales y el callback OAuth de MCP, cada uno con su propia autenticación
  (ver [APP-SETTINGS.md](APP-SETTINGS.md#rutas-http)). No hay endpoints de administración, Swagger ni CORS. El puerto
  lo abre `OnDemandHttpServer` (reemplaza a Kestrel fijo) solo si hay un webhook habilitado o una conexión OAuth en
  curso, y por defecto en `127.0.0.1`.
- **Secretos en disco**: los tokens de MCP se cifran con DataProtection. En Windows sus llaves quedan protegidas con
  DPAPI; en macOS y Linux van en `~/.aspnet/DataProtection-Keys`, que al arrancar queda solo para tu usuario (700, archivos
  600), igual que la base SQLite y `config.json`.
- **Secretos**: solo en appsettings locales (ignorados por git) o variables de entorno.
- Riesgos y pendientes: [Todo/RIESGOS-SEGURIDAD.md](Todo/RIESGOS-SEGURIDAD.md).
