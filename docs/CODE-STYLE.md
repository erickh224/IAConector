# Estilo de código y formato

El repo centraliza las convenciones en **`.editorconfig`** (raíz del repo). Visual Studio, VS Code, Cursor y `dotnet format` lo leen automáticamente.

---

## Objetivo: código compacto y legible

Priorizamos **menos líneas en blanco innecesarias** para que el código sea más visible en pantalla, sin sacrificar claridad en separadores lógicos (por ejemplo, una línea entre dos clases distintas en el mismo archivo).

---

## Reglas clave en `.editorconfig`

| Regla | Efecto |
|-------|--------|
| `dotnet_style_allow_multiple_blank_lines_experimental = false:error` | Marca dos o más líneas en blanco seguidas (IDE2000). `dotnet_diagnostic.IDE2000.severity = warning` le gana: `dotnet build` lo muestra como advertencia, no como error |
| `csharp_style_allow_blank_lines_between_consecutive_braces_experimental = true:silent` (`.editorconfig:140`) | Hoy **permite** una línea en blanco entre llaves de cierre consecutivas, así que IDE2002 no salta aunque su severidad sea `warning` |
| `dotnet_separate_import_directive_groups = false` | **Sin línea en blanco entre grupos de usings** (System, NuGet, IAConector.*) |
| `dotnet_sort_system_directives_first = true` | `using System.*` primero, luego el resto — todo seguido, sin espacios |
| `csharp_style_namespace_declarations = file_scoped:suggestion` | Namespace en una línea (`namespace X.Y.Z;`) |
| `IDE2000` / `IDE2002` (warning) | Analizadores Roslyn de líneas en blanco. Hoy solo IDE2000 marca algo, y como advertencia |

### Usings compactos (sin espacio entre grupos)

Con `dotnet_separate_import_directive_groups = false`:

```csharp
// ✅ Correcto — Microsoft.* (NuGet) y IAConector.* juntos, sin líneas en blanco
using IAConector.Application.Options;
using IAConector.Domain.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.Identity;

// ❌ Evitar — línea en blanco entre grupos distintos
using IAConector.Domain.Models;

using Microsoft.Extensions.Options;
```

En Visual Studio: **Ctrl+R, Ctrl+G** (Organizar usings) respeta esta regla si `.editorconfig` está activo.

Los archivos **ya existentes** no se corrigen solos: ejecuta `dotnet format` (el repo no trae un script de formato).
Tras generar código con IA, revisa que no queden líneas vacías entre `using`.

Así se ve un archivo del repo (recortado de `HerdrDelegationJournal.cs`): una línea en blanco entre los `using` y el
`namespace`, y entre miembros; las constantes y los campos del mismo tipo van seguidos, en bloque.

```csharp
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrDelegationJournal {

    public static readonly TimeSpan EndedRetention = TimeSpan.FromDays(1);
    public static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;

    public HerdrDelegationJournal(IServiceScopeFactory scopeFactory, TimeProvider timeProvider) {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
    }
}
```

Ventajas: menos indentación, sin llaves extra del namespace, menos líneas totales.

---

## Aplicar formato automáticamente

Después de generar o pegar código (incluido el que escribe una IA):

```powershell
# Solo espacios en blanco y usings — NO cambia posición de llaves
dotnet format IAConector.sln whitespace
```

> **No uses** `dotnet format style` — puede mover la `{` a una línea nueva (estilo Allman). Este repo usa `csharp_new_line_before_open_brace = none`.

En **Visual Studio 2026** (requerido para abrir soluciones .NET 10):

1. Cierra y **vuelve a abrir la solución** (para recargar `.editorconfig`).
2. **Herramientas → Opciones → Text Editor → C# → Code Style → General** → activar **Use EditorConfig file for code style and formatting** (si está disponible).
3. **Herramientas → Opciones → Text Editor → C# → Code Style → Formatting → New line** → desmarcar **todas** las casillas “Place open brace on new line for…”.
4. Formatear con **Ctrl+K, Ctrl+D** (Formatear documento).

En **Cursor / VS Code** con C# Dev Kit: `dotnet format` desde terminal (ver arriba).

> **VS 2022** no carga proyectos `net10.0`. Usa VS 2026 o edita con Cursor.

Si tienes **ReSharper** o **CodeMaid**, desactiva su formateo automático de llaves o configúralo para respetar `.editorconfig`.

### Llaves en la misma línea

```csharp
// ✅ Correcto
public ChatIdentityManager(IUnitOfWork unitOfWork) {
    _unitOfWork = unitOfWork;
}

// ❌ Evitar
public ChatIdentityManager(IUnitOfWork unitOfWork)
{
    _unitOfWork = unitOfWork;
}
```

---

## ¿Por qué no hay regla nativa “cero líneas dentro del namespace”?

El formateador Roslyn **no expone** una opción única del tipo “eliminar toda línea en blanco entre miembros del namespace”. Las reglas anteriores cubren el 90 % de los casos:

- Líneas múltiples consecutivas → las marca `IDE2000` (advertencia) y las quita `dotnet format`
- Líneas entre llaves consecutivas → `IDE2002`, hoy sin efecto (ver arriba)
- Namespace file-scoped → evita el bloque `{ }` del namespace clásico

Si necesitas reglas más estrictas (p. ej. StyleCop SA1505/SA1507/SA1508), se puede agregar el paquete `StyleCop.Analyzers` en un `Directory.Build.props` — no está incluido para mantener el proyecto liviano.

---

## Otras convenciones

| Tema | Regla |
|------|-------|
| Indentación | 4 espacios |
| Campos privados | prefijo `_` (camelCase), también las constantes y los `static readonly` privados: `private const int _maxRetries = 3;` |
| Interfaces | prefijo `I` |
| Comentarios | Ninguno en el código de producción (ni `//` ni `///`): los nombres y los métodos chicos dicen la intención. En las pruebas, solo comentarios breves sobre hechos estables |
| `this.` | evitar. No lo controla el build: `dotnet_style_qualification_for_*` tienen el valor `error`, que no es válido (`.editorconfig:28-31`), y no hay severidad para IDE0003, así que compila igual con `this.` |
| Nullable | `enable` para todos los proyectos, en `Directory.Build.props` |
| `csharp_new_line_before_open_brace = none` | Llave `{` en la **misma línea** — `public void Foo() {` |
| **JSON** | Propiedades C# en **PascalCase**. El protocolo del canal local va en **`snake_case`** (`LocalControlProtocol.Json`) — ver [ARCHITECTURE.md](ARCHITECTURE.md#canal-local-de-administración). No hay una API HTTP propia: la única ruta es el webhook de Telegram |
| **Entidades Domain** | **Data Annotations** (`[Table]`, `[Key]`) |

Detalle completo: revisar `.editorconfig` en la raíz.

---

## Reglas que rompen la compilación

Para que nadie (persona o agente) rompa el estilo sin darse cuenta:

| Regla | Dónde se controla | Qué pasa si se rompe |
|---|---|---|
| Nombres del `.editorconfig` (IDE1006: prefijo `_`, prefijo `I`, PascalCase) | `.editorconfig` con severidad `error` y `EnforceCodeStyleInBuild` en `Directory.Build.props` | `dotnet build` falla, igual que en Visual Studio |
| Sin comentarios en el código de producción | Prueba `Architecture/ProductionCodeCommentsTests` (lee cada `.cs` con Roslyn, el compilador de C#, salvo pruebas y migraciones) | `dotnet test` falla y lista `archivo:línea` |

`EnforceCodeStyleInBuild` hace que `dotnet build` (y el CI) apliquen las reglas de estilo del `.editorconfig`, no solo Visual Studio.

Las demás sugerencias de estilo (por ejemplo IDE0046, «el `if` se puede simplificar», o IDE2000, varias líneas en
blanco) siguen como advertencias: se ven, pero no frenan la compilación.

---

## CI (opcional)

```yaml
- name: Verify formatting
  run: dotnet format IAConector.sln --verify-no-changes
```

---

## Referencias

- [Opciones de formato C# (Microsoft)](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/style-rules/csharp-formatting-options)
- [IDE2000 — múltiples líneas en blanco](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/style-rules/ide2000)
- [ARCHITECTURE.md](ARCHITECTURE.md)
