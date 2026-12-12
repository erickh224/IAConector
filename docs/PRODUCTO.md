# IAConector — producto

## En una frase

**Claude con acceso a tu máquina, desde el chat del teléfono**: conversas con Claude por Telegram (o WhatsApp /
Google Chat) y, cuando lo autorizas, trabaja en tu PC —archivos, conectores, agentes de Claude Code en herdr— con
aprobación para lo riesgoso y auditoría de cada acción.

## Para quién

Para quien trabaja con agentes de código en su PC y quiere seguirlos y dirigirlos desde el teléfono: ver qué está
haciendo cada uno, responderles, aprobar permisos, delegarles tareas y recibir aviso cuando terminan.

## Estado actual

| Área | Estado |
|------|--------|
| Chat con Claude con historial, adjuntos y notas de voz | Hecho |
| Telegram privado (polling, sin URL pública) | Hecho, el canal principal |
| Modo Forum: un tema por sesión de herdr, sincronizado solo | Hecho |
| Control de acceso: owners, roles, pendientes, grupos | Hecho; el owner aprueba o bloquea desde Telegram con botones y `/acceso` |
| Conectores MCP remotos (token u OAuth) y locales (stdio) | Hecho; los que fallan quedan «hay que reconectarlo» |
| Política de tools con botones de aprobación y auditoría | Hecho |
| Modo agente con Claude Code local | Hecho |
| herdr: leer, delegar, cambiar modo de permisos, avisos | Hecho |
| Cola durable de turnos con concurrencia | Hecho |
| Administración desde el PC: `iaconector admin` y la app de escritorio (estado, configuración guiada, acceso con PIN) | Hecho; falta el instalador de la app y su actualización automática |
| WhatsApp y Google Chat | MVP: funcionan; los webhooks se rechazan sin firma válida (HMAC de Meta, JWT de Google) |
| Base de conocimiento con búsqueda semántica | No: solo búsqueda por texto en una carpeta local |
| Servidor MCP propio | No |

## Lo que viene

El tablero completo, con prioridades y estado, está en [Todo/BACKLOG.md](Todo/BACKLOG.md). Lo más relevante:

- Que solo el dueño de un turno pueda aprobar sus botones en un grupo.
- Rate limit por usuario.
- Streaming y más tokens para tareas largas.

## Documentos relacionados

- [README](../README.md): qué hace, límites y stack.
- [INSTALACION.md](INSTALACION.md): puesta en marcha.
- [ARCHITECTURE.md](ARCHITECTURE.md): cómo está construido.
- [PROPUESTA-COMERCIAL.md](PROPUESTA-COMERCIAL.md): cómo se podría vender (documento de agosto 2026).
