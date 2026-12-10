# Claude Code local + MCP — cómo se configura y cómo lo usa IAConector

> Guía práctica, no un plan de fases. Todos los comandos de acá se verificaron a mano contra el `claude` real de esta máquina antes de escribirlos — no hay sintaxis inventada.

## La idea

IAConector deja de ser "un bot con su propia lista de MCP servers" y pasa a ser un **orquestador delgado**: conecta Telegram/WhatsApp/etc. con Claude, controla quién puede hablarle y aprueba lo riesgoso — pero la "inteligencia real" (Gmail, Linear, filesystem, lo que sea) se configura **una sola vez, acá, en la CLI de `claude` de esta máquina**, no duplicada dentro del bot.

Dos caminos usan esto hoy:

| Camino | Comando en Telegram | Alcance | Permisos |
|---|---|---|---|
| **`run_agent_task`** (Fase 4) | Se lo pide el asistente solo, cuando el pedido es una tarea de código | Sólo repos en `Workspaces:Repositories` (hoy: `iaconector`) | `auto` + allowlist amplia (`Read`, `Edit`, `Write`, `Glob`, `Grep`, `Bash`, `PowerShell`, `WebFetch`, `WebSearch`). Siempre pide aprobación por botón. |
| **Modo agente** | `/agente on` | Todo lo que cuelgue de `AgentMode:DefaultWorkingDirectory` (hoy: `C:\Users\eesaa_maxxa`) | `bypassPermissions` — sin preguntar por cada acción. La aprobación real es prender el modo (sólo el owner puede). |

Los MCP que agregues acá (Gmail, lo que sea) quedan disponibles para **ambos** caminos automáticamente, sin tocar código de IAConector — siempre que el scope de configuración incluya el directorio de trabajo que cada camino usa (ver más abajo).

## Agregar un MCP server a `claude`

```bash
# Server remoto por HTTP (ej. algo tipo mcp.linear.app, o un Gmail MCP si existe uno confiable)
claude mcp add --transport http gmail https://mcp.ejemplo.com/mcp --scope user

# Con headers (si el server pide un token fijo en vez de OAuth)
claude mcp add --transport http corridor https://app.corridor.dev/api/mcp --header "Authorization: Bearer TOKEN" --scope user

# Server local por stdio (corre como proceso hijo de claude, ej. filesystem/git)
claude mcp add filesystem --scope user -- npx -y @modelcontextprotocol/server-filesystem "C:\Users\eesaa_maxxa"
```

Si el server usa OAuth (como Linear), después de agregarlo autenticá con:

```bash
claude mcp login gmail
```

Esto abre el navegador, hace el login, y guarda el token — `claude` maneja el flujo de OAuth solo, no hay que reimplementar nada (a diferencia de lo que tuvimos que hacer para conectar Linear *desde el bot*, acá es gratis).

### Otros comandos útiles

```bash
claude mcp list             # qué está configurado
claude mcp get gmail        # detalle de un server puntual
claude mcp remove gmail     # sacarlo
claude mcp logout gmail     # limpiar sólo las credenciales OAuth, sin sacar el server
```

## El `--scope` importa (y es la parte que puede confundir)

`claude mcp add` tiene tres scopes:

- **`user`** (recomendado para lo que va a usar el bot): disponible en **cualquier** invocación de `claude`, sin importar desde qué carpeta se ejecute. Esto es lo que necesitás para que tanto `run_agent_task` (que corre en `Downloads\IAConector`) como el modo agente (que corre en `C:\Users\eesaa_maxxa`) vean el mismo MCP.
- **`project`**: sólo aplica cuando el directorio de trabajo es ese proyecto puntual (guarda un `.mcp.json` ahí). Sirve si querés un MCP específico de un repo (ej. algo sólo relevante para `payment-assurance-backend`).
- **`local`** (default si no ponés `-s`): parecido a project pero sin compartirlo si el repo tiene git — queda en tu config personal, no versionado.

**Para MCP de uso general (Gmail, Linear, etc.) usá siempre `--scope user`.** Si lo agregás sin `-s`, queda en `local` y puede no verse desde el otro camino (run_agent_task vs modo agente corren en carpetas distintas).

## Conectores de claude.ai (Gmail, Linear, Calendar, Drive...) — un caso aparte

Si ya tenés conectores de **claude.ai** (los que se ven en el menú `/mcp` de una sesión interactiva, tipo "claude.ai Gmail", distintos de los que agregás vos con `claude mcp add`), son visibles incluso en llamadas headless — confirmado: `claude -p` encontró la tool de Gmail vía `ToolSearch` sin problema.

**Pero conectado ≠ con permiso para usarlo.** Al pedirle de verdad que buscara un correo, la llamada se cortó con:

> *"Claude requested permissions to use mcp__claude_ai_Gmail__search_threads, but you haven't granted it yet."*

Cada herramienta de un conector de claude.ai necesita un permiso otorgado **una vez, a mano, en una sesión interactiva** (cuando Claude pregunta "¿puedo usar esto?" y decís que sí — idealmente eligiendo "permitir siempre" si aparece esa opción). En headless (`-p`, que es lo que usan `run_agent_task` y el modo agente) no hay forma de preguntar, así que si el permiso nunca se otorgó, la tool call se rechaza sola con ese mensaje.

**Antes de asumir que un conector de claude.ai "ya funciona" porque aparece conectado**: probalo una vez desde una sesión interactiva (`claude`, sin `-p`) pidiéndole que use esa herramienta puntual, aprobá el permiso cuando lo pida, y recién ahí confiá en que el bot también va a poder usarlo.

## Gotchas verificados a mano (no supuestos)

- **`npx`/`npm`/`yarn` son `.cmd` en Windows** — si vos agregás un MCP local con `claude mcp add ... -- npx ...`, es la propia CLI de `claude` la que lo lanza, así que no es un problema tuyo (a diferencia de `Maxxa.Infra.Mcp`, que sí tuvo que resolver esto a mano para los MCP locales que IAConector arranca directamente, no vía la CLI de `claude`).
- **Sandbox de directorio**: probé pedirle a `claude -p` (con `acceptEdits` y una allowlist acotada) que creara una carpeta en el Desktop estando parado en `Downloads\IAConector`, y lo bloqueó solo: *"Claude Code may only access files in the allowed working directories for this session"*. O sea, el límite real de qué puede tocar cada camino es el **directorio de trabajo con el que arranca esa invocación puntual** (`WorkingDirectory` en `run_agent_task`, `AgentMode:DefaultWorkingDirectory` en modo agente) — no algo que dependa de qué MCP tengas configurado.
- **`mcp_servers: []` en headless sin nada configurado**: si no agregaste ningún MCP con `claude mcp add`, cualquier `claude -p` arranca sin ninguno — confirmado mirando el evento `system/init` de una corrida real.
- **`claude -p` no puede preguntar interactivamente** — no tiene TTY. Lo que pida aprobación se niega. Por eso `run_agent_task` y el modo agente usan `auto`: el clasificador aprueba lo rutinario (compilar, `tasklist`, reiniciar la API) sin preguntar. Con la allowlist vieja (`git` y `dotnet build/test`) el agente no podía ni ver los procesos para reiniciar el bot.

## Config del lado de IAConector (referencia rápida)

```jsonc
// appsettings.Development.json
"Workspaces": {
  "Repositories": [
    { "Name": "iaconector", "Path": "C:\\Users\\eesaa_maxxa\\Downloads\\IAConector" }
    // más adelante: más repos acá, cuando quieras ampliar run_agent_task
  ]
},
"AgentMode": {
  "DefaultWorkingDirectory": "C:\\Users\\eesaa_maxxa",
  "PermissionMode": "bypassPermissions",
  "TimeoutSeconds": 1800
}
```

Ninguno de estos dos necesita saber nada de qué MCP tenés conectados en `claude` — eso vive enteramente del lado de la CLI, gestionado con `claude mcp add`/`login`/`remove`.

## Pendiente

- No verifiqué que exista un MCP de Gmail oficial/confiable — antes de correr `claude mcp add gmail ...` con una URL real, hay que confirmar que el endpoint sea legítimo (mismo cuidado que tuvimos con Linear: la URL y el mecanismo de auth se verifican antes de conectar cualquier cosa con acceso a datos reales).
- Ver `BACKLOG.md` (`IAC-99`) para el estado y lo que falta probar de punta a punta en modo agente.
