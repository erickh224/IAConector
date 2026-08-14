# Estilo de código y formato

Este template centraliza las convenciones en **`.editorconfig`** (raíz del repo). Visual Studio, VS Code, Cursor y `dotnet format` lo leen automáticamente.

---

## Objetivo: código compacto y legible

Priorizamos **menos líneas en blanco innecesarias** para que el código sea más visible en pantalla, sin sacrificar claridad en separadores lógicos (por ejemplo, una línea entre dos clases distintas en el mismo archivo).

---

## Reglas clave en `.editorconfig`

| Regla | Efecto |
|-------|--------|
| `dotnet_style_allow_multiple_blank_lines_experimental = false:error` | Prohíbe dos o más líneas en blanco seguidas |
| `csharp_style_allow_blank_lines_between_consecutive_braces_experimental = false:error` | Sin línea en blanco entre `{` y `}` consecutivas |
| `dotnet_separate_import_directive_groups = false` | **Sin línea en blanco entre grupos de usings** (System, NuGet, Maxxa.*) |
| `dotnet_sort_system_directives_first = true` | `using System.*` primero, luego el resto — todo seguido, sin espacios |
| `csharp_style_namespace_declarations = file_scoped:suggestion` | Namespace en una línea (`namespace X.Y.Z;`) |
| `IDE2000` / `IDE2002` (warning) | Analizadores Roslyn que marcan violaciones de líneas en blanco |

### Usings compactos (sin espacio entre grupos)

Con `dotnet_separate_import_directive_groups = false`:

```csharp
// ✅ Correcto — AutoMapper (NuGet) y Maxxa.* juntos, sin líneas en blanco
using AutoMapper;
using IAConector.Application.Dtos.Commons;
using IAConector.Application.Modules.Users.Dtos;
using IAConector.Domain.Models;

namespace IAConector.Application.Modules.Users;

// ❌ Evitar — línea en blanco entre grupos distintos
using AutoMapper;

using IAConector.Application.Dtos.Commons;
```

En Visual Studio: **Ctrl+R, Ctrl+G** (Organizar usings) respeta esta regla si `.editorconfig` está activo.

Los archivos **ya existentes** no se corrigen solos: ejecuta `dotnet format` o el script del repo. Tras generar código con IA, revisa que no queden líneas vacías entre `using`.

```csharp
using IAConector.Domain.Models;
namespace IAConector.Application.Modules.Users;

public class UserManager {
    // miembros sin líneas en blanco entre cada uno
}
```

Ventajas: menos indentación, sin llaves extra del namespace, menos líneas totales.

---

## Aplicar formato automáticamente

Después de generar código (Cursor, plantillas, copiar/pegar):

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
public UserAppService(IMapper mapper, IUserManager userManager) {
    _mapper = mapper;
}

// ❌ Evitar
public UserAppService(IMapper mapper, IUserManager userManager)
{
    _mapper = mapper;
}
```

---

## Generación con IA (Cursor)

El archivo `.cursor/rules/csharp-compact-formatting.mdc` indica al agente que no inserte líneas en blanco dentro de namespaces/clases al crear código C#.

---

## ¿Por qué no hay regla nativa “cero líneas dentro del namespace”?

El formateador Roslyn **no expone** una opción única del tipo “eliminar toda línea en blanco entre miembros del namespace”. Las reglas anteriores cubren el 90 % de los casos:

- Líneas múltiples consecutivas → eliminadas por `IDE2000` + `dotnet format`
- Líneas junto a llaves → `IDE2002`
- Namespace file-scoped → evita el bloque `{ }` del namespace clásico

Si necesitas reglas más estrictas (p. ej. StyleCop SA1505/SA1507/SA1508), se puede agregar el paquete `StyleCop.Analyzers` en un `Directory.Build.props` — no está incluido por defecto para mantener el template liviano.

---

## Otras convenciones del template

| Tema | Regla |
|------|-------|
| Indentación | 4 espacios |
| Campos privados | prefijo `_` (camelCase) |
| Interfaces | prefijo `I` |
| `this.` | evitar (error si se usa) |
| Nullable | `disable` en `.csproj` |
| `csharp_new_line_before_open_brace = none` | Llave `{` en la **misma línea** — `public void Foo() {` |
| **JSON API** | Propiedades C# en **PascalCase**; respuestas/requests HTTP en **`snake_case`** — ver [ARCHITECTURE.md](ARCHITECTURE.md#serialización-json--regla-obligatoria) |
| **Entidades Domain** | **Data Annotations** (`[Table]`, `[Key]`) — convención del template |

Detalle completo: revisar `.editorconfig` en la raíz.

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
