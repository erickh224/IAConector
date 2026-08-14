# IAConector — producto potencial (estado actual)

> Documento de producto basado en el código de este repo (agosto 2026).  
> El `README.md` y el resto de `docs/` aún describen la plantilla Maxxa `basic-net10`; este archivo describe **lo que realmente hace hoy** y hacia dónde podría ir.

---

## One-liner

**Asistente Claude en canales de chat** (WhatsApp / Google Chat / Telegram): recibe un mensaje (+ adjunto opcional), llama a Anthropic una vez, responde y deja auditoría en PostgreSQL.

No es todavía una base de conocimiento, ni un servidor MCP, ni una integración Cursor.

---

## Visión vs realidad

| Idea deseada | Estado en el código |
|--------------|---------------------|
| KB aislada de Maxxa (documentos indexados, búsqueda, citas) | **MVP local** — sandbox `Downloads/IA-test` con tools Claude (list/search/read); sin índice vectorial ni MCP aún |
| MCP conectable a Cursor | **No existe** — cero protocolo MCP / tools |
| Conectar Claude | **Hecho** — cliente Anthropic + endpoint de prueba |
| WhatsApp | **Hecho (MVP)** — webhook + outbound Graph API; desactivado por config |
| Google Chat | **Hecho (MVP)** — webhook sync; desactivado por config |
| Telegram | **Hecho** — polling local (default) + webhook opcional; desactivado por config |
| Parecido a la KB Maxxa | Solo en **intención**: Maxxa KB = wiki + tools + datos; esto = puente de chat |

### Posicionamiento recomendado

```text
Hoy:   “Claude en el chat del equipo” (canal + LLM + adjunto del turno)
Mañana: “Puerta conversacional” a una KB propia + tools (MCP / Cursor / chat)
```

Separar responsabilidades:

- **IAConector** → canales, webhooks, media, latencia de respuesta, UX de reply.
- **KB propia** → documentos, indexación, permisos, retrieval, citas.
- **MCP** → exponer la KB (y tools) a Cursor / Claude Desktop / otros agentes.

---

## Qué puede hacer hoy (como producto MVP)

### Flujo principal

```mermaid
sequenceDiagram
    participant Canal as WhatsApp / Google Chat / Telegram
    participant API as IAConector.Api
    participant App as ChatAssistant
    participant Docs as DocumentTextExtractor
    participant Claude as Anthropic Claude
    participant DB as PostgreSQL

    Canal->>API: Webhook mensaje
    API->>App: HandleInbound (sync GChat / async WA)
    alt Trigger (@ia / @bot / mención) o adjunto
        App->>DB: chat_interactions (processing)
        opt Adjuntos
            App->>Docs: Extraer texto (solo text/*)
            Note over App,Claude: PDF/imagen van como media a Claude
        end
        App->>Claude: CompleteAsync (1 turno)
        App->>DB: completed + tokens
        App-->>Canal: Respuesta texto
    end
```

### Capacidades concretas

1. **Preguntar a Claude por HTTP**  
   `POST /api/v1/claude/test` con `{ "prompt": "hola" }` → respuesta + tokens. Útil para validar API key sin chat.

2. **Asistente en WhatsApp Cloud API**  
   - Verificación Meta (`GET` hub challenge).  
   - Mensajes entrantes (`POST`); procesamiento en background (`Task.Run`).  
   - Respuesta por Graph API.  
   - Triggers: `@ia`, `@asistente`, `@bot` (configurables).  
   - Adjuntos: descarga media; texto plano se extrae; imagen/PDF se envían a Claude.

3. **Asistente en Google Chat**  
   - `POST /api/v1/webhooks/google-chat`.  
   - Por defecto responde **síncrono** `{ "text": "..." }` (modo HTTP endpoint de Chat).  
   - Mención al bot o keywords de trigger.

4. **Asistente en Telegram**  
   - **Polling** (`UsePolling: true`, default): sin URL pública; ideal para local.  
   - **Webhook** (`UsePolling: false`): `POST /api/v1/webhooks/telegram` (+ `WebhookSecretToken` opcional).  
   - Chats privados: procesa todos los mensajes por defecto.  
   - Grupos: mención/`@bot`/keywords según config.  
   - Adjuntos: foto, documento, audio/voice → Claude.

5. **Auditoría**  
   Tabla `api.chat_interactions`: canal, estado, modelo, tokens, mime del adjunto, errores.

6. **Scaffolding heredado (no es el producto)**  
   CRUD Users + demos de transacción EF — resto de la plantilla.

### Límites explícitos del MVP

- **Un solo turno**: Claude no recibe historial de conversación.
- **Sin tools / function calling**: no consulta DB, wiki ni APIs.
- **Extracción de documentos**: solo `text/*` UTF-8. PDF/Office no se “leen” como texto; PDF/imagen van multimodal a Claude.
- **Sin índice de conocimiento**: no hay upload, carpetas, embeddings, búsqueda semántica ni citas a fuentes persistentes.
- **WhatsApp async frágil**: fire-and-forget; si el proceso muere, se pierde el trabajo (sin cola durable).
- **Google Chat**: sin validación fuerte de JWT/firma del request en el adapter.
- **API Key** implementada pero **comentada** en `Program.cs`.
- **Sin MCP / Cursor channel**.

---

## Arquitectura (lo que importa al producto)

| Capa | Rol |
|------|-----|
| `IAConector.Api` | Webhooks, endpoint Claude test, composition root |
| `IAConector.Application` | `ChatAssistant*` (orquestación), `ClaudeTest*` |
| `IAConector.Domain` | `ChatInteraction`, User (template) |
| `Maxxa.Shared.Abstractions` | Ports: `IClaudeClient`, chat inbound/outbound/media, `IDocumentTextExtractor` |
| `Maxxa.Infra.Anthropic` | HTTP a Anthropic Messages API |
| `Maxxa.Infra.WhatsApp` / `GoogleChat` | Adapters de canal |
| `Maxxa.Infra.Documents` | Extracción mínima de texto |
| `Maxxa.Infra.EntityFramework` | PostgreSQL + migraciones al arranque |

Canales modelados: `WhatsApp = 1`, `GoogleChat = 2` únicamente.

---

## Superficie HTTP actual

| Método | Ruta | Producto |
|--------|------|----------|
| `POST` | `/api/v1/claude/test` | Smoke Claude |
| `GET`/`POST` | `/api/v1/webhooks/whatsapp` | Canal WhatsApp |
| `POST` | `/api/v1/webhooks/google-chat` | Canal Google Chat |
| `*` | `/api/v1/users/...` | Template (ignorable para el producto) |

Swagger: al arrancar la API (puertos locales tipicos `5170` / `7079`, o `8080` en Docker).

---

## Configuración relevante

Sección | Para qué
--------|--------
`ConnectionStrings:DefaultConnection` | Obligatorio (falla al arrancar si falta)
`Anthropic:ApiKey` (+ Model / BaseUrl) | Obligatorio para cualquier path Claude
`ChatAssistant:*` | Keywords, límites de adjunto/texto/respuesta, `SystemPrompt`
`WhatsApp:*` | `Enabled`, tokens Meta, verify, app secret
`GoogleChat:*` | `Enabled`, sync replies, service account (adjuntos/async)

Plantilla completa: `IAConector.Api/appsettings.template.json`.  
Docker Compose levanta API + Postgres pero **no** inyecta Anthropic ni secretos de chat.

---

## Roadmap hacia “KB aislada + MCP + chats”

Orden sugerido (nada de esto está implementado salvo lo marcado):

1. **Probar el MVP actual** (Claude test → un canal).
2. **KB mínima propia**  
   - Modelo documento/colección, storage (disco/S3), ingest (md/pdf/txt).  
   - Retrieval simple (full-text o embeddings + pgvector).  
   - Inyectar contexto recuperado en el `SystemPrompt` / user content del `ChatAssistant`.
3. **MCP server**  
   - Tools tipo `search_knowledge`, `get_document`, `list_collections`.  
   - Conectar en Cursor (`mcp.json`) y opcionalmente Claude Desktop.
4. **Memoria multi-turno** por `ConversationId`.
5. **Cola durable** para WhatsApp (reemplazar `Task.Run`).
6. **Auth** de webhooks + API key / JWT en superficies no-webhook.
7. Renombrar namespaces `Maxxa.Infra.*` → marca propia si el producto es **aislado de Maxxa**.

---

## Qué falta para probarlo (checklist)

### A. Arranque local (mínimo)

- [ ] .NET 10 SDK (`global.json`)
- [ ] PostgreSQL con la BD creada (la app migra al arrancar; no crea la BD)
- [ ] Completar `ConnectionStrings:DefaultConnection` en `appsettings.Development.json` (o env)
- [ ] Completar `Anthropic` (al menos `ApiKey`) — hoy **no** está en `appsettings.json` / Development; copiar desde `appsettings.template.json`
- [ ] `dotnet restore` / `build` / `run --project IAConector.Api`
- [ ] Smoke: `POST /api/v1/claude/test` body `{ "prompt": "Di hola en una frase" }`

### B. WhatsApp E2E

- [ ] App Meta + número Cloud API
- [ ] `WhatsApp:Enabled=true` + AccessToken, PhoneNumberId, VerifyToken (y AppSecret recomendado)
- [ ] URL pública HTTPS → `.../api/v1/webhooks/whatsapp` (ngrok / cloudflare tunnel)
- [ ] Suscribir webhook y pasar el challenge
- [ ] Enviar mensaje con `@ia ...` y verificar reply + fila en `chat_interactions`

### C. Google Chat E2E

- [ ] App de Google Chat con HTTP endpoint → `.../api/v1/webhooks/google-chat`
- [ ] `GoogleChat:Enabled=true` (dejar `UseSynchronousReplies=true` para la primera prueba)
- [ ] Mencionar al bot o usar keyword; verificar respuesta sync

### D. Adjuntos

- [ ] `.txt` / `text/*` → texto extraído en el prompt
- [ ] Imagen o PDF → multimodal a Claude (no hay OCR/Office local)
- [ ] No esperar búsqueda sobre una librería de documentos

### E. Docker

- [ ] `docker compose up --build` + inyectar `Anthropic__ApiKey` (y connectors) por env
- [ ] No confiar en `/health` del comentario de compose: el proyecto HealthCheck **no** está en esta solución

### F. Seguridad antes de uso real

- [ ] No commitear `appsettings*.json` con secretos (el Development local puede tener connection strings sensibles)
- [ ] Activar `ApiKeyMiddleware` para endpoints no-webhook
- [ ] Validar firmas WhatsApp / JWT Google Chat

### G. Visión KB + MCP (bloquea “probar como KB Maxxa”)

- [ ] Definir modelo de documentos + API de ingest/search
- [ ] Implementar retrieval y wire al ChatAssistant
- [ ] Implementar host MCP y registrar tools en Cursor
- [ ] Tests del dominio chat/KB (hoy solo hay tests del módulo Users template)

---

## Prueba más corta posible (recomendación)

Si solo quieres validar que el proyecto “vive”:

1. Postgres + connection string.  
2. `Anthropic:ApiKey`.  
3. `dotnet run --project IAConector.Api`.  
4. Swagger → `POST /api/v1/claude/test`.

WhatsApp/Google Chat son el siguiente escalón y dependen de cuentas externas + URL pública.
