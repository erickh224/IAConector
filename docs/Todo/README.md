# Todo — tablero de mejoras de IAConector

> Carpeta de trabajo del producto. Aquí vive **lo que falta**, no lo que ya existe.
> Lo que el sistema hace hoy está en [`../PRODUCTO.md`](../PRODUCTO.md); la arquitectura de la plantilla en [`../ARCHITECTURE.md`](../ARCHITECTURE.md).

## Qué hay acá

| Archivo | Para qué |
|---------|----------|
| [`00-ARQUITECTURA-OBJETIVO.md`](00-ARQUITECTURA-OBJETIVO.md) | A dónde va el producto: "Claude con acceso a mi máquina desde el celular". Diagrama, piezas nuevas y las 5 decisiones de diseño que mandan. |
| [`01-PLAN-AGENTE-LOCAL-MCP.md`](01-PLAN-AGENTE-LOCAL-MCP.md) | **El plan de implementación.** 6 fases, entregables por fase, archivos concretos a tocar, criterios de aceptación. |
| [`02-AUTENTICACION-AUTORIZACION.md`](02-AUTENTICACION-AUTORIZACION.md) | Cómo se evita que cualquiera use el bot: identidades, roles, enrolamiento, grupos y aprobaciones. Detalle de la Fase 0. |
| [`03-CLAUDE-LOCAL-Y-MCP.md`](03-CLAUDE-LOCAL-Y-MCP.md) | Guía práctica: cómo agregar MCP servers a la CLI de `claude` de esta máquina (Gmail, etc.) y cómo los usan `run_agent_task` y el modo agente — comandos verificados a mano, no supuestos. |
| [`BACKLOG.md`](BACKLOG.md) | Todas las mejoras con ID (`IAC-XX`), prioridad y estado. Es el tablero: acá se agrega todo lo nuevo que se nos ocurra. |
| [`RIESGOS-SEGURIDAD.md`](RIESGOS-SEGURIDAD.md) | Los P0 que hay que cerrar **antes** de darle a Claude shell y filesystem de la máquina. Leerlo antes de la Fase 3. |

## Cómo se usa

1. **Idea nueva** → una fila en `BACKLOG.md` con ID nuevo, prioridad y una línea de "por qué". Nada más.
2. Si la idea es grande (varias sesiones de trabajo) → además un `02-PLAN-<tema>.md` acá y se enlaza desde el backlog.
3. **Al empezar** un ítem: estado `🔨 En curso` en el backlog.
4. **Al terminar**: estado `✅ Hecho` + una línea en la columna "Resultado" (commit, PR o archivo). No se borran filas: el backlog es también historial.
5. Cuando una fase completa queda cerrada, se resume en `../PRODUCTO.md` (que describe el estado real) y acá queda el registro.

## Estados

| Símbolo | Significado |
|---------|-------------|
| `⬜ Pendiente` | Aceptado, sin empezar |
| `🔨 En curso` | Alguien lo está haciendo |
| `✅ Hecho` | Mergeado y probado |
| `🧊 Congelado` | Decidimos no hacerlo ahora (con motivo) |
| `❌ Descartado` | No se hace (con motivo) |

## Resumen de la meta (una línea)

Pasar de **"bot de Telegram que le pregunta a Claude una cosa por vez"** a **"puesto de trabajo remoto: desde el celular le pido a Claude que trabaje en mi máquina, con sus herramientas locales y los MCP de Google/Linear/etc., con aprobación humana para lo peligroso y auditoría de todo"**.
