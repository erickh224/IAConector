# IAConector: reglas para agentes

Lee `docs/ARCHITECTURE.md` y `docs/CODE-STYLE.md` antes de cambiar código.

El producto es Telegram ↔ sesiones de Claude Code en herdr. WhatsApp, Google Chat, el asistente sobre la API de
Anthropic, MCP, el modo agente, el conocimiento local, la voz con OpenAI, Elastic APM, Docker, los restos de PostgreSQL, el radar
de sesiones y el adaptador de webhook genérico salieron en diciembre de 2026: no los vuelvas a agregar sin que se
pida. Su código está en el repo `IAConector-referencias` (junto a este) y en el tag `archivo/antes-del-recorte`.

## Lo que rompe la compilación o las pruebas
- Nombres según `.editorconfig`: campos privados, constantes privadas y `static readonly` privados con prefijo `_` en camelCase (`private const int _maxRetries = 3;`); interfaces con `I`; tipos y miembros en PascalCase. `dotnet build` falla si no (IDE1006 como error).
- Cero comentarios en el código de producción, ni `//` ni `///`. La prueba `ProductionCodeCommentsTests` lo revisa. En las pruebas, solo comentarios breves sobre hechos estables.

## Antes de dar algo por terminado
- `dotnet build IAConector.sln` sin errores.
- `dotnet test` desde `IAConector.Tests` en verde.

## Otras reglas
- Código e identificadores en inglés, autodescriptivos. Documentación y textos que ve el usuario en español neutro con tuteo.
- Solo dependencias con licencia libre para uso comercial (MIT, Apache-2.0, BSD), revisadas en la versión exacta.
- No abrir puertos TCP salvo que Telegram use webhook.
- Un cambio al modelo de datos lleva su migración de EF; el bot la aplica solo al arrancar.
- Commits sin Co-Authored-By ni menciones a herramientas de IA.
