# Autenticación y autorización del chatbot

> Diseño de agosto de 2026, cuando el bot tenía varios canales y un asistente con herramientas. Sirve como
> razonamiento del modelo de identidades y roles; lo que rige hoy está en [`../ARCHITECTURE.md`](../ARCHITECTURE.md#seguridad)
> y en [`RIESGOS-SEGURIDAD.md`](RIESGOS-SEGURIDAD.md). El plan que cita (`01-PLAN-AGENTE-LOCAL-MCP.md`) está en el repo
> `IAConector-referencias`, carpeta `docs/planes`.

---

## 0. Punto de partida: la identidad ya la tenés

No hay que construir login, ni passwords, ni sesiones web. **Telegram ya autenticó al usuario por vos.**

Cada update trae:

```jsonc
{
  "message": {
    "from": { "id": 123456789, "is_bot": false, "username": "erick", "first_name": "Erick" },
    "chat": { "id": 123456789, "type": "private" },
    "text": "@ia hola"
  }
}
```

Ese `from.id`:

- Es **numérico, único y permanente** por cuenta de Telegram.
- **No es falsificable por el cliente**: el update no lo manda el usuario, lo manda el servidor de Telegram sobre TLS, y sólo lo recibís vos porque tenés el bot token.
- Es la credencial. No hace falta nada más para *autenticar*.

Lo que falta entonces **no es autenticación, es autorización**: decidir qué IDs entran y qué puede hacer cada uno.

> ⚠️ **Filtrar por `id`, nunca por `username`.** El `@usuario` es mutable: cualquiera puede soltar el suyo y otro tomarlo. El `id` no cambia nunca.

---

## 1. Las tres amenazas concretas

| # | Amenaza | Cómo pasa | Defensa |
|---|---------|-----------|---------|
| **A1** | Un desconocido encuentra `@conection_ia_bot` y le escribe por privado | Los bots de Telegram son **públicos por diseño**: no existe forma de impedir que te escriban, sólo de ignorarlos | Allowlist por `user_id` (§2) |
| **A2** | Alguien agrega el bot a un grupo, o un tercero escribe en un grupo autorizado | Autorizar un `chat_id` **no** autoriza a todos los que están adentro | Autorizar chat **y** remitente (§4) |
| **A3** | En un grupo, otro aprieta el botón "✅ Permitir" de una aprobación que era tuya | El `callback_query` viene con su propio `from.id`, que puede ser distinto al que originó el job | Autorizar el callback contra el dueño del job (§5) — **el error clásico** |

A1 es el que preocupa hoy. A2 y A3 aparecen recién con grupos y aprobaciones, pero se diseñan ahora porque después duele.

---

## 2. Nivel 1 — Allowlist estática (empezar por acá)

Lo mínimo que cierra A1. Media hora de trabajo.

```jsonc
// appsettings
"Telegram": {
  "AllowedUserIds": [ 123456789 ],     // tu user_id
  "AllowedChatIds": [ ],               // vacío = sin grupos
  "ProcessAllPrivateChats": true,      // se evalúa DESPUÉS de la allowlist
  "RequireTriggerInGroups": true
}
```

Reglas no negociables:

1. **Fail-closed**: `AllowedUserIds` vacío = **nadie pasa**. Nunca "si no hay lista, permitir todo" — es el default que convierte un descuido de config en un bot abierto.
2. El chequeo va **antes** de cualquier llamada a Anthropic. Un no autorizado no debe costarte un token.
3. Respuesta genérica al rechazado (`"No tengo acceso habilitado para vos."`) — no revelar que existe una lista, ni quién está en ella.
4. Loguear siempre el intento: `user_id`, `username`, `chat_id`, texto truncado. Es tu único radar.

**Para conocer tu `user_id`:** mandale `/start` al bot y mirá el log del update entrante (o usá `@userinfobot`). Anotarlo y listo.

Limitación: agregar a alguien exige tocar config y reiniciar. Aceptable para vos solo; molesto en cuanto sean tres.

---

## 3. Nivel 2 — Identidades en base de datos + enrolamiento (el objetivo)

Cuando quieras sumar gente sin redeployar. Es el diseño que recomiendo dejar armado.

### 3.1 Modelo

```csharp
// IAConector.Domain/Models/ChatIdentity.cs
[Table("chat_identities", Schema = "api")]
public class ChatIdentity {
    public Guid Id { get; set; }
    public string Channel { get; set; } = null!;          // Telegram | WhatsApp | GoogleChat
    public string ExternalUserId { get; set; } = null!;    // from.id — clave real
    public string? DisplayName { get; set; }               // sólo informativo, puede cambiar
    public string Status { get; set; } = "pending";        // pending | active | blocked
    public string Role { get; set; } = "guest";            // owner | operator | reader | guest
    public DateTime CreatedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? LastSeenAt { get; set; }
}
```

Índice único sobre `(Channel, ExternalUserId)`. El `Role` es lo que después consume la matriz de permisos (§6).

### 3.2 Dos flujos de alta (elegir uno, o los dos)

**Opción A — Aprobación desde el chat (la más cómoda).**

1. Un desconocido escribe → se crea `ChatIdentity` en `pending`, **no se procesa el mensaje**.
2. Al `owner` le llega: *"Juan Pérez (`id 987…`) pide acceso"* con botones `✅ Aprobar (reader)` / `✅ Aprobar (operator)` / `❌ Rechazar` / `🚫 Bloquear`.
3. Al aprobar, la identidad pasa a `active` y al solicitante le llega el aviso.
4. `blocked` es terminal: no vuelve a notificarte (si no, un bot te spamea a pedidos).

Ventaja: onboarding sin salir de Telegram, y reutiliza la misma infraestructura de botones inline que necesitás para las aprobaciones de tools (Fase 3). Se construye una vez, sirve dos veces.

**Opción B — Código de invitación de un solo uso.**

1. Vos: `/invitar operator` → el bot devuelve un código (`A7K-92X`), válido 15 minutos, un solo uso.
2. La otra persona: `/vincular A7K-92X` → queda `active` con ese rol.
3. Tabla `invite_codes`: `code`, `role`, `expires_at`, `used_by`, `used_at`.

Ventaja: no dependés de estar mirando el celular. El código se comparte por otro canal, lo que además da una segunda prueba de identidad ("el que me lo pasó por WhatsApp es el mismo que lo usó").

### 3.3 Comandos de administración

| Comando | Rol requerido | Qué hace |
|---------|---------------|----------|
| `/usuarios` | owner | Lista identidades con estado y rol |
| `/aprobar <id> <rol>` | owner | Activa una `pending` |
| `/bloquear <id>` | owner | Pasa a `blocked` (terminal) |
| `/rol <id> <rol>` | owner | Cambia el rol |
| `/invitar <rol>` | owner | Genera código de un solo uso |
| `/vincular <codigo>` | cualquiera | Canjea el código |
| `/quiensoy` | cualquiera activo | Muestra tu id, rol y límites |

El primer `owner` se siembra por config (`Telegram:OwnerUserIds`) — que la base arranque sin dueño y el primero que escriba se autoproclame sería un agujero de manual.

---

## 4. Grupos: autorizar el chat **no** autoriza a la gente

Esta es la parte que se hace mal casi siempre.

En un grupo autorizado hay N personas. Si sólo validás `chat_id`, cualquiera de esas N manda comandos con **tus** permisos.

Reglas:

1. **Doble condición**: el `chat_id` debe estar permitido **y** el `from.id` debe ser una identidad `active`. Ambas, siempre.
2. **El rol efectivo en grupo es el del remitente**, no el del grupo.
3. **Herramientas sensibles deshabilitadas en grupos.** `run_agent_task`, escritura y `bash` sólo por privado: en un grupo la salida la ve todo el mundo (puede incluir contenido de tus archivos) y las aprobaciones se vuelven ambiguas.
4. **Privacy mode de BotFather activado** (es el default): en grupos el bot sólo recibe mensajes que lo mencionan o que son comandos. Reduce muchísimo lo que ve. Dejarlo así salvo que haya un motivo fuerte.
5. Si el bot es agregado a un grupo no autorizado → salir solo (`leaveChat`) y avisarte.

---

## 5. Aprobaciones: autorizar el botón, no sólo el mensaje

Cuando implementes el gate de la Fase 3, el `callback_query` **es otro update, con su propio remitente**:

```jsonc
{ "callback_query": { "id": "…", "from": { "id": 987654321 }, "data": "approve:job_abc" } }
```

Si aceptás cualquier callback cuyo `data` matchee, **cualquiera que vea el mensaje puede aprobar tu ejecución de shell**. Chequeos obligatorios:

1. `callback_query.from.id` **es el mismo** que originó el job (o tiene rol `owner`).
2. El job existe, está en `awaiting_approval` y no venció.
3. El `callback_data` es de un solo uso: al resolverse, se edita el mensaje quitando los botones (`reply_markup` vacío) para que no se pueda apretar dos veces.
4. Meter en el `callback_data` un token opaco aleatorio ligado al job, no sólo el id (Telegram limita a 64 bytes — alcanza de sobra).
5. Responder siempre con `answerCallbackQuery` (con o sin permiso) para que el botón deje de girar; si no está autorizado: *"Esta aprobación no es tuya."*

---

## 6. Autorización: de binario a matriz

"Puede / no puede" no alcanza en cuanto el bot ejecuta cosas. El permiso efectivo sale de **dos** dimensiones:

```
decisión_efectiva = min( lo que permite el ROL , lo que permite la POLÍTICA DE LA TOOL )
```

`deny` siempre gana. Un `operator` no obtiene `allow` sobre una tool marcada `ask`, y un `owner` tampoco salta un `deny`.

| Capacidad | owner | operator | reader | guest |
|-----------|:-----:|:--------:|:------:|:-----:|
| Chatear / preguntar | ✅ | ✅ | ✅ | ✅ (rate-limit bajo) |
| Adjuntar documentos | ✅ | ✅ | ✅ | ❌ |
| Leer KB local (`IA-test`) | ✅ | ✅ | ✅ | ❌ |
| MCP remoto de lectura (Linear, Google) | ✅ | ✅ | ✅ | ❌ |
| MCP remoto de escritura (crear issue, mandar mail) | ask | ask | ❌ | ❌ |
| MCP local de lectura (filesystem, git status) | ✅ | ✅ | ❌ | ❌ |
| MCP local de escritura | ask | ❌ | ❌ | ❌ |
| `run_agent_task` (Claude Code en tus repos) | ask | ❌ | ❌ | ❌ |
| Comandos de administración | ✅ | ❌ | ❌ | ❌ |

Ajustable, pero el principio se mantiene: **las capacidades destructivas viven sólo en `owner`, y aun ahí pasan por aprobación**.

---

## 7. Dónde vive el código

El chequeo **no** va en `TelegramUpdateParser` — si no, hay que repetirlo en WhatsApp y Google Chat, y algún día uno queda sin él.

```
Update entrante (Telegram/WhatsApp/GChat)
        │
        ▼
  IChatIdentityResolver     ← ¿quién es? (busca/crea ChatIdentity)
        │
        ▼
  IChatAuthorizationPolicy  ← ¿puede usar el bot en este chat?
        │                      (status active + chat permitido + rol)
        ▼
  IRateLimiter              ← ¿no se pasó de mensajes/tokens?
        │
        ▼
  ICurrentChatUser (scoped) ← se publica en el scope de DI
        │
        ▼
  AgentJob encolado → AgentOrchestrator
        │
        ▼
  IToolPolicy (por tool)    ← ¿este rol puede ESTA herramienta?
        │
        ▼
  IApprovalGate             ← si es `ask`: botón, y validar quién lo aprieta
```

`ICurrentChatUser` es el análogo de `ICurrentUserContext` que ya existe en `IAConector.Domain/Services/Security/` — mismo patrón, mismo lugar. Así el orquestador y las tools saben quién pidió sin que nadie lo pase por parámetro (y sin que se pueda "olvidar").

Interfaces nuevas, todas en `IAConector.Abstractions`:

```csharp
public interface IChatIdentityResolver {
    Task<ChatIdentityInfo> ResolveAsync(InboundChatMessage message, CancellationToken ct = default);
}

public interface IChatAuthorizationPolicy {
    Task<AuthorizationDecision> AuthorizeAsync(ChatIdentityInfo identity, InboundChatMessage message, CancellationToken ct = default);
}

public sealed record AuthorizationDecision(bool Allowed, string? Reason, string Role);
```

---

## 8. Los endpoints HTTP son otro problema

La autorización del chat no cubre `/api/v1/*`. Ahí:

- **`ApiKeyMiddleware` activo** (hoy está escrito y comentado en `Program.cs`). Esto **no** depende de mover secretos: es descomentar una línea y verificar las exclusiones de `/health` y `/swagger`.
- Endpoints de administración de identidades (si se agregan): API key **y** rol, no sólo API key.
- CORS `AllowAnyOrigin` no tiene sentido para un servicio sin front propio.

---

## 9. Cosas que NO protegen (para no confundirse)

| Falsa sensación de seguridad | Por qué no |
|------------------------------|------------|
| "El bot no está publicado, nadie sabe el @" | Los @ de bots son enumerables y aparecen en buscadores. Seguridad por oscuridad. |
| "Uso `RequireTriggerInGroups`" | Es UX (evita que responda a todo), no autorización. |
| "Filtro por `username`" | Mutable. Se filtra por `id`. |
| "Está en mi máquina, detrás de NAT" | El bot alcanza a Telegram *saliendo*: cualquiera en internet le llega igual. El NAT no protege nada acá. |
| "El bot token es secreto" | Es necesario, no suficiente. Y si se filtra, el atacante puede drenar tus updates con `getUpdates` — cosa que la allowlist no evita. Por eso el token se rota igual al cierre. |

---

## 10. Estado de implementación (2026-08-13)

**Implementado** — el Nivel 2 completo, saltando el Nivel 1 (la allowlist estática quedó subsumida en `ChatAccess:Owners`):

| Pieza | Archivo |
|-------|---------|
| Modelo multicanal | `IAConector.Domain/Models/ChatPrincipal.cs`, `ChatIdentity.cs`, `ChatConversation.cs` |
| Constantes de roles/estados | `IAConector.Domain/Tools/ChatAccessConst.cs` |
| Portador del remitente | `IAConector.Domain/Services/Security/ICurrentChatUser.cs` + `Application/Services/Security/CurrentChatUser.cs` |
| Persistencia de identidades | `Application/Modules/Identity/ChatIdentityManager.cs` |
| Decisión de acceso | `Application/Modules/Identity/ChatAccessAppService.cs` |
| Configuración | `Application/Options/ChatAccessOptions.cs` + sección `ChatAccess` en appsettings |
| Punto de control | `Application/Modules/ChatAssistant/ChatAssistantAppService.cs` (un solo lugar, los 3 canales) |
| Índices y FK | `IAConector.Infra.EntityFramework/Configurations/ChatAccessConfiguration.cs` |
| Migración | `20260813235506_AddChatAccessModel` |

### Cómo autorizarte la primera vez

Es fail-closed a propósito, así que el bot no te va a responder hasta que te agregues:

1. Levantá la API y escribile al bot por Telegram.
2. En el log aparece el rechazo con el bloque exacto para copiar:
   `Acceso denegado (pending_approval): canal=Telegram usuario=123456789 …`
3. Pegá tu id en `appsettings.Development.json`:
   ```json
   "ChatAccess": { "Owners": [ { "channel": "Telegram", "externalUserId": "123456789", "displayName": "Erick" } ] }
   ```
4. Reiniciá. `BootstrapAsync` crea el principal `owner` y su identidad `active`.

Para aprobar a otra persona mientras no existan los comandos de admin (`IAC-09f`): su identidad ya quedó en `api.chat_identities` con estado `pending`; se le crea un `chat_principals` con el rol y se enlaza por `principal_id`.

### Qué falta de este documento

- Enrolamiento por botón / código de invitación (`IAC-09c`, `IAC-09d`)
- Comandos de administración (`IAC-09f`)
- Rate limit (`IAC-07`)
- Matriz por herramienta y apagado de tools sensibles en grupos → llega con `IToolPolicy` en la Fase 3 (`IAC-49`)
- Validación del `callback_query` en aprobaciones (`IAC-09i`), junto con el gate de la Fase 3
- `ApiKeyMiddleware` (`IAC-03`): cambia cómo se llama a la API en desarrollo, queda a criterio de cuándo activarlo

---

## 11. Orden de implementación sugerido

| Paso | Qué | Esfuerzo | Cierra |
|------|-----|----------|--------|
| 1 | Allowlist estática fail-closed + log de rechazos | ~30 min | A1 |
| 2 | `ApiKeyMiddleware` activo | ~10 min | Endpoints HTTP |
| 3 | Rate limit por `user_id` | ~1 h | Abuso y loops |
| 4 | `ChatIdentity` + `IChatIdentityResolver` + `IChatAuthorizationPolicy` | ~1 día | Base de todo lo demás |
| 5 | Enrolamiento (aprobación por botón o código de invitación) | ~1 día | Alta sin redeploy |
| 6 | Roles + matriz de capacidades | ~medio día | Autorización fina |
| 7 | Reglas de grupo (doble condición, tools sensibles off) | ~medio día | A2 |
| 8 | Validación del `callback_query` en aprobaciones | junto con Fase 3 | A3 |

**Los pasos 1 y 2 se pueden hacer hoy y no tocan ninguna credencial.** Es el 90 % del riesgo cubierto con 40 minutos de trabajo.
