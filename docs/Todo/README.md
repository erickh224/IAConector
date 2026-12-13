# Todo — lo que falta en IAConector

> Aquí vive **lo que falta**, no lo que ya existe. Lo que el sistema hace hoy está en [`../PRODUCTO.md`](../PRODUCTO.md)
> y cómo está construido, en [`../ARCHITECTURE.md`](../ARCHITECTURE.md).

| Archivo | Para qué |
|---------|----------|
| [`BACKLOG.md`](BACKLOG.md) | Las mejoras pendientes con ID (`IAC-XX`), prioridad y estado |
| [`RIESGOS-SEGURIDAD.md`](RIESGOS-SEGURIDAD.md) | Cada riesgo con lo que lo mitiga en el código (`archivo:línea`) o marcado como abierto |
| [`02-AUTENTICACION-AUTORIZACION.md`](02-AUTENTICACION-AUTORIZACION.md) | El diseño original del control de acceso (agosto de 2026) |

Los planes de las funciones retiradas en diciembre de 2026 (arquitectura objetivo con MCP y agente local, plan de
implementación, guía de MCP en la CLI de `claude`) y el backlog de esa época están en el repo `IAConector-referencias`,
carpeta `docs/planes`.

## Cómo se usa

1. **Idea nueva**: una fila en `BACKLOG.md` con ID nuevo, prioridad y una línea de por qué.
2. **Al empezar**: estado `🔨`. **Al terminar**: `✅` y una línea en «Resultado» (commit o archivo).
3. Cuando algo queda hecho, se refleja en `../PRODUCTO.md`.

| Símbolo | Significado |
|---------|-------------|
| `⬜` | Pendiente |
| `🔨` | En curso |
| `✅` | Hecho |
| `🧊` | Congelado, con motivo |
| `❌` | Descartado, con motivo |
