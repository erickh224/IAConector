# Arquitectura

## Stack tecnológico (.NET 10)

| Componente | Versión / nota |
|------------|----------------|
| Runtime | `net10.0` (LTS) |
| EF Core + Npgsql | 10.x (`Directory.Build.props`) |
| Swashbuckle | 10.x — OpenAPI 2.x (`Microsoft.OpenApi`) |
| Ardalis Specification | 9.3.1 (compatible con EF 10) |
| Hosting | `WebApplication` / minimal APIs (sin `WebHostBuilder`) |
| Docker | `mcr.microsoft.com/dotnet/aspnet:10.0` |

Versiones centralizadas en `Directory.Build.props`; SDK fijado en `global.json`.

## Modelo: Capas Maxxa con ports compartidos

Este template aplica Clean Architecture pragmática:

- **Ports** (contratos) → `Maxxa.Shared.Abstractions`
- **Adapters** (implementaciones) → `Maxxa.Infra.*`
- **Casos de uso** → `Maxxa.{Service}.Application`
- **Composition root** → `Maxxa.{Service}.Api`

## Grafo de dependencias (base)

```
Api
 ├── Application ──► Domain
 │                └── Shared.Abstractions
 └── Infra.EntityFramework ──► Domain + Shared.Abstractions
```

**Opcionales** (flags `--dapper`, `--s3`, `--healthcheck`):

```
 ├── Infra.Dapper ──► Shared.Abstractions        (--dapper)
 ├── Infra.AmazonS3 ──► Shared.Abstractions      (--s3)
 └── Maxxa.Infra.HealthCheck                     (--healthcheck)
```

**Application nunca referencia Infra.** Solo conoce interfaces de `Shared.Abstractions`.

## Responsabilidad por capa

| Capa | Proyecto | Responsabilidad |
|------|----------|-----------------|
| Domain | `Maxxa.{Service}.Domain` | Entidades, value objects, utilidades de dominio |
| Application | `Maxxa.{Service}.Application` | Managers (reglas), AppServices (orquestación), DTOs, mappings |
| Abstractions | `Maxxa.Shared.Abstractions` | `IUnitOfWork`, `IRepositoryAsync`, `IBlobStorage`, specifications |
| Infra | `Maxxa.Infra.*`, `Maxxa.Infra.HealthCheck` | EF Core, S3, Dapper, health checks — adapters y utilidades de hosting |
| Api | `Maxxa.{Service}.Api` | Endpoints, middleware, registro DI, migraciones al arrancar |

## Ports vs Adapters

| Port (Shared.Abstractions) | Adapter (Infra) |
|------------------------------|-----------------|
| `IUnitOfWork` | `Maxxa.Infra.EntityFramework.UnitOfWork` |
| `IRepositoryAsync<T>` | `Maxxa.Infra.EntityFramework.RepositoryAsync<T>` |
| `IDapperRepository<T>` | `Maxxa.Infra.Dapper.DapperRepository<T>` *(con `--dapper`)* |
| `IBlobStorage` | `Maxxa.Infra.AmazonS3.Services.BlobStorageS3Service` *(con `--s3`)* |
| *(hosting)* | `Maxxa.Infra.HealthCheck` *(con `--healthcheck`)* |

## Flujo de una petición CRUD

```mermaid
flowchart LR
    HTTP --> Endpoints
    Endpoints --> AppService
    AppService --> Manager
    Manager --> IUnitOfWork
    Manager --> IDapperRepository
    IUnitOfWork --> UnitOfWork
    IDapperRepository --> DapperRepo
    UnitOfWork --> PostgreSQL
    DapperRepo --> PostgreSQL
```

Secuencia detallada:

```
HTTP Request
  → Endpoint (Api) — por defecto Minimal APIs; Controllers opcional
    → AppService (Application) — FluentValidation de DTOs
      → Manager (Application, reglas de negocio)
        → IUnitOfWork / IRepositoryAsync (writes, transacciones)
        → IDapperRepository (reads, listados)
          → UnitOfWork / DapperRepository (Infra, en runtime vía DI)
            → PostgreSQL
```

- **Writes** (create/update/delete): EF Core vía `IUnitOfWork`
- **Reads** (get/list): Dapper vía `IDapperRepository<T>`

## Endpoints vs Controllers

| Enfoque | Estado en template | Cuándo usarlo |
|---------|-------------------|---------------|
| **Minimal APIs** (`UserEndpoints.cs`) | **Por defecto** | Nuevo código, menos boilerplate, alineado con .NET 10 |
| **Controllers MVC** (`Controllers/UsersController.cs`) | Opcional (archivo comentado) | Equipos que prefieren `[ApiController]`, filtros MVC o migración desde APIs legacy |

`AddControllers()` y `MapControllers()` ya están registrados en `Program.cs`. Para cambiar a Controllers:

1. Descomentar el contenido de `Api/Controllers/UsersController.cs`
2. Comentar `app.MapUserEndpoints()` en `Program.cs` (evita rutas duplicadas)

## Serialización JSON — regla obligatoria

El código C# usa **PascalCase** en clases y propiedades. **La salida HTTP (request/response JSON) siempre debe ser `snake_case` en minúsculas**, alineada con PostgreSQL (`created_at`, `user_id`, etc.).

| Capa | Convención |
|------|------------|
| Código C# | PascalCase en propiedades (`CreatedAt`, `UserId`) |
| JSON API | `snake_case` (`created_at`, `user_id`) |
| PostgreSQL | `snake_case` (EF `UseSnakeCaseNamingConvention()`) |

**No romper esta regla** al agregar endpoints, controllers, DTOs o middleware.

Configuración en `Program.cs`:

| Mecanismo | Uso |
|-----------|-----|
| **System.Text.Json** + `MaxxaJsonSerializerOptions` | Minimal APIs, Controllers MVC y logs — `snake_case`, ISO8601 UTC, `DateOnly` |
| **LocalDatesEnrichingConverter** | Enriquecimiento `*_local` + `time_zone` en DTOs de respuesta |

Si agregas un serializer nuevo, configura explícitamente `snake_case` antes de exponer endpoints.

## FluentValidation y MediatR

El template registra ambos en `AddApplicationServiceLayer()`:

- **FluentValidation**: `AddValidatorsFromAssembly` — validators en `Application/Modules/{Entidad}/Validators/`
- **MediatR** + `ValidationBehaviour`: validación automática en handlers `IRequest<T>`

**Patrón por defecto (módulo User):** el `AppService` invoca `IValidator<T>` antes de delegar al Manager. Ver `CreateUserDtoValidator` y `UserAppService`.

**Patrón alternativo (MediatR):** crear `Command`/`Query` + `Handler`; `ValidationBehaviour` ejecuta validators sin llamada manual.

## Data Annotations en entidades

Las entidades de Domain usan **Data Annotations** (`[Table]`, `[Key]`, `[DatabaseGenerated]`) en lugar de Fluent API / `IEntityTypeConfiguration`.

Ventajas en este template:

- Mapeo tabla/columna visible junto al modelo — menos archivos
- `[Table("users", Schema = "api")]` alimenta Dapper (`Schema`, `TableName`) y EF
- Convención Maxxa: simplicidad sobre pureza teórica de Domain

EF complementa con `UseSnakeCaseNamingConvention()` para columnas sin anotar explícitamente.

## Auditoría UTC y fechas locales

### Persistencia (siempre incluido)

- Entidades implementan `IHasCreationTime`, `IHasModificationTime`, `ICreationAudited`, `IModificationAudited` (`Domain/Models/Auditing/`).
- `PosgreSqlDbContext.ApplyAuditInfo()` asigna `CreatedAt`, `UpdatedAt`, `CreatorUserId`, `LastModifiedUserId` en UTC al guardar.
- Columnas `DateTime` mapeadas a `timestamp with time zone` en PostgreSQL.
- **No setear fechas manualmente** en managers para create/update — el DbContext las aplica.

### API (siempre incluido)

- DTOs de respuesta implementan `IEnrichWithLocalDates`; propiedades audit con `[LocalizableDate]`.
- JSON incluye UTC (`created_at`) + local (`created_at_local`) + `time_zone`.
- Zona horaria: `RegionalSettings:TimeZoneId` (default `America/Santiago`) — sin multi-tenant.

### Lecturas: EF vs Dapper

| Flag | GetById / List / validaciones de lectura |
|------|------------------------------------------|
| Sin `--dapper` | EF (`IRepositoryAsync` + specifications) |
| Con `--dapper` | SQL vía `IDapperRepository` (escrituras siguen con EF) |

## Migraciones al arrancar (Kubernetes)

`Program.cs` ejecuta `MigrateAsync()` y seed al iniciar cada pod. En despliegues con **réplicas concurrentes** (K8s, ECS):

- EF Core usa **bloqueo en PostgreSQL** durante `MigrateAsync` — solo un pod aplica migraciones; los demás esperan
- Es seguro para escalar por concurrencia de tráfico una vez levantados
- El seed debe ser **idempotente** (insertar solo si no existe)

Para pipelines muy estrictos, las migraciones pueden moverse a un Job de CI/CD; el template mantiene auto-migrate por conveniencia en dev y despliegues Maxxa.

## Transacciones

Usar `IUnitOfWork.ExecuteInTransactionWithStrategyAsync` en el **Manager** para operaciones multi-entidad. Incluye retry de Npgsql y manejo commit/rollback.

Ejemplo en el módulo **User**: `UserManager.CreateBatchWithAuditLogAsync` (commit) y `UserManager.DemonstrateTransactionRollbackAsync` (rollback). Endpoints de demostración bajo tag **Users**:

- `POST api/v1/users/transaction_demo/success`
- `POST api/v1/users/transaction_demo/failure`

## Adapters opcionales

Al generar con `dotnet new maxxa-basic-net10 --s3`, se incluye `Maxxa.Infra.AmazonS3`. Sin el flag, el proyecto S3 no se copia y Api no lo referencia.

Para agregar manualmente un adapter:

1. Crear proyecto `Maxxa.Infra.{Tecnologia}`
2. Implementar el port de `Shared.Abstractions`
3. Exponer `Add{Tecnologia}(IServiceCollection, IConfiguration)` 
4. Registrar solo en `Program.cs` (Api)

## Identidad del servicio (`ServiceInfo`)

Literales que dependen del nombre del microservicio (header API Key, Serilog, health checks, APM, carpeta Api para migraciones EF design-time) viven en un solo punto:

`Domain/Tools/ServiceInfo.cs`

Al generar con `dotnet new maxxa-basic-net10 -n ApiNotificaciones`, el token `IAConector` se reemplaza en toda la solución, incluida esa clase:

| Constante | Ejemplo tras `-n ApiNotificaciones` |
|-----------|-------------------------------------|
| `ApiKeyHeaderName` | `X-API-KEY-MAXXA-ApiNotificaciones-BACKEND` |
| `SerilogApplicationName` | `api ApiNotificaciones` |
| `HealthCheckDisplayName` | `Api ApiNotificaciones.Backend` |
| `ApiProjectFolder` | `ApiNotificaciones.Api` |

Usar `ServiceInfo.*` en `Program.cs`, middlewares y cualquier código que necesite el nombre del servicio. En `appsettings.template.json`, usar el mismo token `IAConector` en `ElasticApm:ServiceName` y similares.

## Autenticación por API Key (opcional)

El template trae `ApiKeyMiddleware` (`Api/Filters/ApiKeyMiddleware.cs`) pero **no está activo** por defecto: en `Program.cs` la línea está comentada:

```csharp
//app.UseMiddleware<ApiKeyMiddleware>();   // ~línea 131
```

### Cómo activarlo

1. Descomentar `app.UseMiddleware<ApiKeyMiddleware>();` en `Program.cs`.
2. Configurar claves en `appsettings.json` → sección **`ApiKeys`** (ver `appsettings.template.json`, líneas 10-12):

```json
"ApiKeys": [
  "clave-valida-1",
  "clave-valida-2"
]
```

3. Reiniciar la Api.

### Comportamiento

| Aspecto | Detalle |
|---------|---------|
| Origen de claves | `configuration.GetSection("ApiKeys")` — arreglo en JSON |
| Múltiples claves | Sí — un elemento por clave en el arreglo, o varias en un string con `;` |
| Header | `ServiceInfo.ApiKeyHeaderName` (ej. `X-API-KEY-MAXXA-MiServicio-BACKEND`) |
| Sin clave / clave inválida | `401 Unauthorized` / `403 Forbidden` |
| Rutas libres | `/health`, `/health-ui`, `/api/Generate` |
| Swagger | Esquema ApiKey ya registrado en `AddSwaggerGen` — probar desde `/swagger` |

Detalle de configuración y ejemplos de request: [APP-SETTINGS.md — API Key](APP-SETTINGS.md#api-key-opcional--desactivado-por-defecto).

## Convenciones de nombres

| Elemento | Patrón | Ejemplo |
|----------|--------|---------|
| Entidad | `{Nombre}` | `User` |
| Manager | `{Nombre}Manager` / `I{Nombre}Manager` | `UserManager` |
| AppService | `{Nombre}AppService` / `I{Nombre}AppService` | `UserAppService` |
| Endpoints | `{Nombre}Endpoints.Map{Nombre}Endpoints` | `UserEndpoints` |
| DTOs | `Create/Update/{Nombre}Dto` | `CreateUserDto` |

DI registra automáticamente clases que terminan en `Manager` o `AppService` (`ToolRegisterDependencyExtensionHelper`).

## Organización de la solución (Visual Studio)

Carpetas lógicas en `IAConector.sln` (no afectan rutas en disco):

| Carpeta | Proyectos |
|---------|-----------|
| **Api** | `{Service}.Api` |
| **Core** | `{Service}.Domain`, `{Service}.Application` |
| **Shared** | `Maxxa.Shared.Abstractions` |
| **Infrastructure** | `Maxxa.Infra.*`, `Maxxa.Infra.HealthCheck` |
| **tests** | `{Service}.Tests` — pruebas unitarias (xUnit) |

> La carpeta de solución se llama **Infrastructure** (inglés, estándar .NET). Los proyectos de infra usan el prefijo `Maxxa.Infra.*`; `Maxxa.Infra.HealthCheck` es utilidad de hosting compartida entre microservicios (PostgreSQL + HealthChecks UI) y vive en la misma carpeta lógica porque no define ports en Abstractions.

`Maxxa.Infra.HealthCheck` registra endpoints `/health` y `/health-ui`, checks de PostgreSQL cuando hay `ConnectionStrings:DefaultConnection`, y el storage del UI (InMemory en net8; PostgreSQL o InMemory en net10 según configuración).
