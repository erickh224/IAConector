# IAConector — producto

## En una frase

**Tus sesiones de Claude Code, desde el teléfono**: cada sesión que corre en herdr en tu PC tiene su tema en un grupo
de Telegram; ahí ves lo que hace, le escribes, respondes sus permisos y preguntas con botones y te enteras cuando
termina. No usa ninguna API de IA de pago.

## Para quién

Para quien trabaja con agentes de código en su PC y quiere seguirlos y dirigirlos desde el teléfono: ver qué está
haciendo cada uno, responderles, aprobar permisos, darles tareas y recibir aviso cuando terminan.

## Estado actual

| Área | Estado |
|------|--------|
| Telegram privado y grupo con temas (polling, sin URL pública; webhook opcional) | Hecho, el único canal |
| Modo Forum: un tema por sesión de herdr, sincronizado solo, con el estado como ícono | Hecho |
| Escribirle a una sesión desde su tema, con adjuntos, citas y reacciones | Hecho |
| Permisos y preguntas de Claude Code con botones; `/si`, `/no`, `/k`, `/parar`, `/modo` | Hecho |
| Turnos escritos en la terminal reflejados en el tema, avance de los turnos largos, «🔍 Pasos» y «📄 PDF» | Hecho |
| Abrir sesiones desde el chat (`/nuevo`, «Abrir sesión aquí») y la sesión controlador siempre abierta | Hecho |
| Control de acceso: owners, roles, pendientes con botones, `/acceso` | Hecho |
| Administración desde el PC: `iaconector admin` y la app de escritorio (estado, configuración guiada con QR, acceso con PIN) | Hecho |
| Instalación por sistema con arranque automático y supervisor | Hecho. En Windows, instalador de la app y el bot con actualización desde una carpeta local (Velopack); falta publicarlo en Releases y firmarlo |
| Cola durable de mensajes con concurrencia | Hecho |

## Lo que salió en el recorte de diciembre de 2026

WhatsApp, Google Chat, el asistente general sobre la API de Anthropic (historial, adjuntos, voz con OpenAI, política
y auditoría de tools), MCP, el modo agente con Claude Code local sin herdr, el conocimiento local, Elastic APM, Docker
y los restos de PostgreSQL. Después salieron el radar de sesiones, que solo usaba el asistente, y el adaptador de
webhook genérico de los canales retirados.
El código está en el repo `IAConector-referencias` y en el tag `archivo/antes-del-recorte` (ver el
[README](../README.md#código-retirado)).

## Lo que viene

El tablero está en [Todo/BACKLOG.md](Todo/BACKLOG.md). Lo más relevante:

- Publicar el instalador en Releases, firmarlo y que la actualización sea automática.
- Revocar las llaves de los servicios que ya no se usan.
- Rate limit por persona.

## Documentos relacionados

- [README](../README.md): qué hace, límites y stack.
- [INSTALACION.md](INSTALACION.md): puesta en marcha.
- [ARCHITECTURE.md](ARCHITECTURE.md): cómo está construido.
- [PROPUESTA-COMERCIAL.md](PROPUESTA-COMERCIAL.md): la propuesta de agosto de 2026, para el producto anterior al recorte.
