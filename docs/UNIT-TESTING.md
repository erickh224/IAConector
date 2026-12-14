# Pruebas unitarias

Las pruebas verifican la lógica sin levantar el bot ni conectarse a Telegram, Claude Code o herdr. Lo que toca la base
corre contra SQLite en memoria (o en un archivo temporal), con las migraciones reales aplicadas.

```powershell
dotnet test IAConector.sln
dotnet test IAConector.Tests --filter "FullyQualifiedName~Forum"   # un grupo
```

## Stack

| Paquete | Versión | Uso |
|---------|---------|-----|
| xUnit | 2.9.3 | `[Fact]`, `[Theory]` |
| AwesomeAssertions | 9.6.0 | `result.Should().Be(...)` |
| Moq | 4.20.72 | Mocks de ports (`IHerdrSessionManager`, `ITelegramBotApi`, `IHerdrClient`, `IChatOutboundClient`, ...) |
| coverlet.collector | 6.0.4 | Cobertura (`--collect:"XPlat Code Coverage"`) |
| Avalonia.Headless | la de Avalonia (`$(AvaloniaVersion)`) | Abre las vistas de la app de escritorio sin pantalla |
| Microsoft.CodeAnalysis.CSharp | 4.14.0 | Lee el código con Roslyn en `ProductionCodeCommentsTests` |

## Organización

```
IAConector.Tests/
├── Desktop/                → app de escritorio: ViewModels con fakes, vistas sin pantalla y su canal contra un bot real en memoria
├── Domain/                 → reglas puras
├── Infra/                  → adaptador de Telegram: parser, Markdown, tablas, rate limit, errores de temas
│   ├── Documents/          → HTML del PDF (escapes, enlaces, tablas), búsqueda del navegador
│   ├── Herdr/              → cliente de la CLI de herdr, su caché y el lanzador de procesos
│   ├── LocalControl/       → canal local: límites del protocolo, nombre del canal y de punta a punta por una tubería o socket reales
│   └── Persistence/        → SQLite con las migraciones reales: cola, retención, temas, delegaciones (`SqliteTestDatabase`)
├── Architecture/           → reglas que hacen fallar `dotnet test` (no la compilación): sin comentarios en producción
├── Modules/
│   ├── ChatCommands/       → despacho de comandos, textos y ayuda, temas sin sesión
│   ├── ChatInbound/        → entrada de cada mensaje: mención, acceso, entrega al tema de una sesión, aviso fuera de ellas
│   ├── Forum/              → sincronización herdr ↔ temas, opciones del foro, a qué sesión pertenece un tema
│   ├── HerdrSessions/      → lectura de pantallas, actividad, delegación, modo de permisos
│   ├── Identity/           → acceso al grupo del foro, reglas de administración del acceso
│   ├── LocalAdmin/         → PIN (huella, pausa, reinicio), sesiones y autorización de los pedidos locales
│   ├── Pairing/            → vincular con Telegram por códigos
│   └── SessionMedia/       → adjuntos a una sesión y archivos que devuelve
└── Services/               → cola, retención, arranque automático, supervisor, configuración guiada, HTTP bajo demanda
```

El proyecto referencia Application, Domain, IAConector.Abstractions, todos los adaptadores (`IAConector.Infra.Telegram`,
`IAConector.Infra.Herdr`, `IAConector.Infra.Documents`, `IAConector.Infra.LocalControl`,
`IAConector.Infra.EntityFramework`) e `IAConector.Desktop`. Los `Manager` son `internal`; Application los expone con
`<InternalsVisibleTo Include="IAConector.Tests" />`, igual que Desktop, Infra.EntityFramework, Infra.Herdr e
Infra.LocalControl.

## Patrones

- **Nombres**: `{Clase}Tests.cs`. La mayoría de los métodos son una frase en inglés con guiones bajos
  (`Production_code_has_no_comments`); unos 100 siguen `{Método}_{Escenario}_{Resultado}`
  (`TickAsync_WhenHerdrIsDown_WarnsOnceAndSaysWhenItIsBack`).
- **Fakes antes que mocks** cuando el colaborador tiene estado (por ejemplo `ForumFakes.cs`: mapa de temas y
  gateway en memoria que registran lo creado, cerrado y borrado).
- **Base real, no mocks de la base**: lo que pasa por `IUnitOfWork` corre con el `UnitOfWork` de verdad sobre SQLite en
  memoria con las migraciones aplicadas (`Infra/Persistence/SqliteTestDatabase.cs`; por ejemplo
  `Modules/LocalAdmin/LocalAdminTestHost.cs`), así el test prueba las consultas reales.
- **Loggers de tipos internos**: Moq no puede crear `ILogger<T>` cuando `T` es `internal`; usa un logger propio que
  registre los mensajes.
- **App de escritorio**: los ViewModels se prueban con los fakes de `Desktop/DesktopFakes.cs` (canal, controlador del
  servicio, entorno, lanzador de archivos y un `ManualTicker` que dispara los temporizadores a mano), nunca con el bot
  instalado: ningún test inicia ni detiene un bot de verdad. `DesktopChannelIntegrationTests` habla con un
  `LocalControlServer` real sobre un canal con nombre propio y una carpeta temporal. `DesktopShellHeadlessTests` abre la
  ventana con Avalonia.Headless (`HeadlessUnitTestSession`, una sola sesión compartida) y revisa los textos de cada pantalla.
- **Casos reales**: para formateo de Telegram, usa como entrada el texto real que llegó (por ejemplo una tabla de
  caja leída de herdr).

## Qué probar

| Sí | No (o con otro tipo de test) |
|----|------------------------------|
| Reglas de acceso, sincronización de temas, parseo de herdr y Telegram | Llamadas reales a Telegram, Claude Code o herdr |
| Errores esperados de APIs externas (tema borrado, 429, 409) simulados | El arranque del bot contra un bot de Telegram real |
| Migraciones, cola de trabajos y retención contra SQLite (`Infra/Persistence`) | |
| Formateo de mensajes con entradas reales | El arranque de `Program.cs` |

Regla práctica: si hay un `if` de negocio, un cálculo o un error esperado, merece un test.
