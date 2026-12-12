# Pruebas unitarias

Las pruebas verifican la lógica sin levantar la API ni conectarse a Telegram, Claude o herdr. Lo que toca la base
corre contra SQLite en memoria (o en un archivo temporal), con las migraciones reales aplicadas.

```powershell
dotnet test IAConector.sln
dotnet test IAConector.Tests --filter "FullyQualifiedName~Forum"   # un grupo
```

## Stack

| Paquete | Uso |
|---------|-----|
| xUnit | `[Fact]`, `[Theory]` |
| FluentAssertions | `result.Should().Be(...)` |
| Moq | Mocks de ports (`IUnitOfWork`, `IHerdrClient`, `ITelegramBotApi`, ...) |
| coverlet.collector | Cobertura (`--collect:"XPlat Code Coverage"`) |

## Organización

```
IAConector.Tests/
├── Domain/                 → reglas puras
├── Infra/                  → adaptador de Telegram: parser, Markdown, tablas, rate limit, errores de temas
│   └── Documents/          → HTML del PDF (escapes, enlaces, tablas), búsqueda del navegador
├── Modules/
│   ├── ChatAssistant/      → detección de fallas de conectores MCP
│   ├── Forum/              → sincronización herdr ↔ temas, opciones del foro
│   ├── HerdrSessions/      → lectura de pantallas, actividad, delegación, modo de permisos
│   ├── Identity/           → acceso al grupo del foro
│   ├── Mcp/                → alta y estado de servidores MCP
│   └── Users/              → módulo de ejemplo de la plantilla
└── Services/               → compuerta de aprobaciones
```

El proyecto referencia Application, Domain, IAConector.Abstractions y los adaptadores con lógica propia que vale la pena
probar (`IAConector.Infra.Telegram`, `IAConector.Infra.Herdr`, `IAConector.Infra.Documents`). Los `Manager` son `internal`; Application los expone con
`<InternalsVisibleTo Include="IAConector.Tests" />`.

## Patrones

- **Nombres**: `{Clase}Tests.cs` y métodos `{Método}_{Escenario}_{Resultado}`.
- **Fakes antes que mocks** cuando el colaborador tiene estado (por ejemplo `ForumFakes.cs`: mapa de temas y
  gateway en memoria que registran lo creado, cerrado y borrado).
- **Repositorios con especificaciones**: el mock de `IRepositoryAsync<T>` evalúa la especificación sobre una lista
  en memoria (`spec.Evaluate(lista)`), así el test prueba el filtro real.
- **Loggers de tipos internos**: Moq no puede crear `ILogger<T>` cuando `T` es `internal`; usa un logger propio que
  registre los mensajes.
- **Casos reales**: para formateo de Telegram, usa como entrada el texto real que llegó (por ejemplo una tabla de
  caja leída de herdr).

## Qué probar

| Sí | No (o con otro tipo de test) |
|----|------------------------------|
| Reglas de acceso, sincronización de temas, parseo de herdr y Telegram, políticas de tools | Llamadas reales a Telegram, Claude o herdr |
| Errores esperados de APIs externas (tema borrado, 429, 409) simulados | El arranque de la API contra un bot real |
| Migraciones, cola de trabajos y retención contra SQLite (`Infra/Persistence`) | |
| Formateo de mensajes con entradas reales | El arranque de `Program.cs` |

Regla práctica: si hay un `if` de negocio, un cálculo o un error esperado, merece un test.
