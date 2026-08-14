# Pruebas unitarias

Guía para escribir, ejecutar y mantener pruebas unitarias en microservicios generados desde este template.

---

## ¿Por qué son importantes?

Las pruebas unitarias verifican **unidades pequeñas de código de forma aislada** (un método, una regla de negocio, un validador) sin levantar la API ni conectar a PostgreSQL.

| Beneficio | Qué evita en producción |
|-----------|-------------------------|
| **Detectar regresiones** | Un cambio en `UserManager` rompe el delete sin que nadie lo note hasta QA |
| **Documentar comportamiento** | El test dice: *“si el usuario no existe, lanza CustomFriendlyException”* |
| **Refactorizar con confianza** | Puedes reorganizar código sabiendo que los tests avisan si cambió el contrato |
| **Feedback rápido** | `dotnet test` en segundos vs. probar manualmente en Swagger |
| **CI/CD** | El pipeline puede bloquear un merge si los tests fallan |

En microservicios Maxxa, donde varios equipos comparten el mismo template, los tests son la red de seguridad que mantiene la calidad cuando cada servicio evoluciona por su cuenta.

---

## ¿Cuándo escribir pruebas unitarias?

### Sí — prioridad alta

| Capa / componente | Ejemplo en este template | Motivo |
|-------------------|--------------------------|--------|
| **Domain** | `EntityUtils`, value objects, reglas puras | Sin dependencias externas; tests rápidos y estables |
| **Application — Manager** | `UserManager` (reglas `CanCreate`, `CanUpdate`, `CanDelete`) | Aquí vive la lógica de negocio |
| **Application — Validators** | FluentValidation (`CreateUserDtoValidator`) | Validaciones son reglas explícitas fáciles de probar |
| **Application — Behaviors** | `ValidationBehaviour`, mapeos complejos | Evita que un pipeline roto pase desapercibido |
| **Utilidades compartidas** | Helpers de `Domain/Tools` | Se reutilizan en muchos módulos |

### Sí — prioridad media

| Capa / componente | Cuándo |
|-------------------|--------|
| **AppService** | Cuando orquesta varios managers o transforma DTOs con lógica no trivial |
| **Specifications** | Filtros dinámicos, paginación con reglas especiales |
| **Middlewares** | `ApiKeyMiddleware`, manejo de errores — con mocks de `HttpContext` |

### No (o usar otro tipo de test)

| Qué | Alternativa |
|-----|-------------|
| Endpoints HTTP completos | **Integration tests** (`WebApplicationFactory`) |
| EF Core / migraciones / SQL real | **Integration tests** con Testcontainers o BD de prueba |
| Configuración DI en `Program.cs` | Smoke test manual o integration test |
| CRUD trivial sin reglas | Opcional; el costo del test puede superar el beneficio |
| Código generado (migraciones EF) | No testear |

**Regla práctica:** si hay un `if` de negocio, un cálculo, una validación o una excepción esperada → merece al menos un test.

---

## Proyecto de pruebas en la solución

```
IAConector.sln
├── src/backend/ …                    → código productivo
└── tests/
    └── IAConector.Tests/    → pruebas unitarias
        ├── Domain/                   → tests de Domain (sin mocks)
        └── Modules/
            └── Users/                → tests de Application por módulo
```

Al generar con `dotnet new maxxa-basic-net10 -n MiServicio`, el proyecto de tests se renombra a **`MiServicio.Tests`**.

### Stack

| Paquete | Uso |
|---------|-----|
| **xUnit** | Framework de tests (`[Fact]`, `[Theory]`) |
| **Moq** | Mocks de interfaces (`IUnitOfWork`, `IDapperRepository`, …) |
| **FluentAssertions** | Aserciones legibles (`result.Should().Be(2)`) |
| **coverlet.collector** | Cobertura de código en CI |

### Referencias del proyecto de tests

El proyecto **solo referencia**:

- `{Service}.Application`
- `{Service}.Domain`
- `Maxxa.Shared.Abstractions`

**No referencia** `Maxxa.Infra.*` ni `{Service}.Api`. Los ports se mockean; la infra se prueba en integration tests.

### Acceso a clases `internal`

Los `Manager` son `internal` en Application. El template expone el ensamblado al proyecto de tests:

```xml
<!-- IAConector.Application.csproj -->
<InternalsVisibleTo Include="IAConector.Tests" />
```

Tras renombrar el servicio, actualiza el nombre en ese nodo (ej. `MiServicio.Tests`).

---

## Ejecutar tests

```powershell
# Toda la solución
dotnet test IAConector.sln

# Solo el proyecto de tests
dotnet test IAConector.Tests

# Con salida detallada
dotnet test IAConector.Tests --logger "console;verbosity=detailed"

# Con cobertura (requiere reportgenerator opcional)
dotnet test IAConector.Tests --collect:"XPlat Code Coverage"
```

Visual Studio / VS Code: **Test Explorer** → Run All.

---

## Convenciones de nombres

```
{ClaseBajoPrueba}Tests.cs
{Metodo}_{Escenario}_{ResultadoEsperado}
```

Ejemplos incluidos en el template:

- `GetByIdAsync_WhenUserExists_ReturnsUser`
- `GetByIdAsync_WhenUserNotFound_ThrowsCustomFriendlyException`
- `DeleteAsync_WhenUserExists_ReturnsTrue`

---

## Cómo escribir un test de Manager (patrón)

Los managers dependen de **ports** (`IUnitOfWork`, `IDapperRepository<T>`). En unit tests se reemplazan por **mocks**:

```csharp
var unitOfWorkMock = new Mock<IUnitOfWork>();
var dapperMock = new Mock<IDapperRepository<User>>();
var repositoryMock = new Mock<IRepositoryAsync<User>>();

dapperMock.Setup(x => x.Schema).Returns("api");
dapperMock.Setup(x => x.TableName).Returns("users");
unitOfWorkMock.Setup(x => x.Repository<User>()).Returns(repositoryMock.Object);

var sut = new UserManager(unitOfWorkMock.Object, dapperMock.Object);

// Act + Assert ...
```

Ver implementación completa en:

`IAConector.Tests/Modules/Users/UserManagerTests.cs`

---

## Cómo escribir un test de Domain (sin mocks)

Cuando la lógica es pura (sin BD, sin HTTP):

```csharp
[Fact]
public void GetTableInfo_User_ReturnsTableAndSchemaFromAttribute() {
    var (tableName, schema) = EntityUtils.GetTableInfo<User>();

    tableName.Should().Be("users");
    schema.Should().Be("api");
}
```

Ver: `IAConector.Tests/Domain/EntityUtilsTests.cs`

---

## Al crear un nuevo módulo CRUD

Checklist mínimo de tests sugeridos:

1. **Domain** — reglas puras, enums, helpers del módulo (si existen).
2. **Manager** — cada regla en `CanCreate` / `CanUpdate` / `CanDelete`:
   - registro no existe → excepción esperada
   - registro duplicado → excepción esperada
   - operación válida → mock de repositorio + `SaveChangesAsync` verificado
3. **Validator** — campo requerido, longitud, formato (cuando agregues FluentValidation).
4. **ListAsync** — paginación y filtros con mock de Dapper.

Estructura de carpetas en tests (espeja Application):

```
IAConector.Tests/
└── Modules/
    └── Productos/
        └── ProductoManagerTests.cs
```

---

## Tests de integración (fuera de alcance de este doc)

Para flujos HTTP + PostgreSQL reales, crea un proyecto separado (ej. `{Service}.IntegrationTests`) con:

- `WebApplicationFactory<Program>`
- Testcontainers PostgreSQL o BD local de CI

No mezcles integration tests en el proyecto unitario: son más lentos y requieren infraestructura.

---

## CI/CD

Incluye en tu pipeline:

```yaml
- name: Test
  run: dotnet test IAConector.sln --no-build --verbosity normal
```

Ejecutar `dotnet test` **después** de `dotnet build` en cada PR.

---

## Referencias

- [CRUD-GUIDE.md](CRUD-GUIDE.md) — dónde vive la lógica que debes probar
- [ARCHITECTURE.md](ARCHITECTURE.md) — capas y dependencias (qué mockear)
- [xUnit documentation](https://xunit.net/)
- [Moq](https://github.com/devlooped/moq)
