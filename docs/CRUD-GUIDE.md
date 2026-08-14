# Guía CRUD — Crear un módulo desde el template

Use el módulo **User** como referencia. Copie la carpeta `Application/Modules/Users` y adapte nombres.

## Flujo CRUD (referencia)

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

## Paso 1 — Domain: entidad

Archivo: `Maxxa.{Service}.Domain/Models/{Entidad}.cs`

Use **Data Annotations** para mapear tabla y clave — es la convención del template (simple y explícita):

```csharp
[Table("products", Schema = "api")]
public class Product {
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
```

`[Table]` define schema/tabla para EF y para Dapper (`IDapperRepository<T>.Schema` / `TableName`).

## Paso 2 — Application: DTOs

Carpeta: `Application/Modules/{Entidad}/Dtos/`

- `{Entidad}Dto.cs` — respuesta
- `Create{Entidad}Dto.cs` — alta
- `Update{Entidad}Dto.cs` — modificación

## Paso 3 — Application: Manager (reglas de negocio)

Archivos: `I{Entidad}Manager.cs`, `{Entidad}Manager.cs`

El Manager inyecta `IUnitOfWork` de `Maxxa.Shared.Abstractions.Persistence`:

```csharp
private readonly IUnitOfWork _unitOfWork;

public async Task<Product> CreateAsync(Product model) {
    model.CreatedAt = DateTime.UtcNow;
    await _unitOfWork.Repository<Product>().AddAsync(model);
    await _unitOfWork.SaveChangesAsync();
    return model;
}
```

Reglas de validación van en métodos privados `CanCreate`, `CanUpdate`, `CanDelete`.

En **create**, valide unicidad por campo de negocio (ej. email), no por `Id` — un alta nuevo suele llegar con `Id = 0`.

## Paso 4 — Application: AppService (orquestación)

Archivos: `I{Entidad}AppService.cs`, `{Entidad}AppService.cs`

- Recibe DTOs, usa AutoMapper, delega al Manager
- Invoca FluentValidation antes del Manager (ver paso 5)
- No accede a DbContext ni Infra directamente

## Paso 5 — Application: FluentValidation (DTOs)

Carpeta: `Application/Modules/{Entidad}/Validators/`

Ejemplo (`CreateUserDtoValidator.cs`): valida formato y longitud antes de llegar al Manager.

Los validators se registran solos con `AddValidatorsFromAssembly`. En el **AppService** (patrón por defecto):

```csharp
await ValidateAsync(_createValidator, valModel);
```

Si usa **MediatR** (`IRequest` + Handler), `ValidationBehaviour` ejecuta los mismos validators automáticamente.

## Paso 6 — AutoMapper

En `Application/Mappings/AutoMapping.cs`:

```csharp
CreateMap<ProductDto, Product>().ReverseMap();
CreateMap<CreateProductDto, Product>().ForMember(d => d.Id, o => o.Ignore());
CreateMap<UpdateProductDto, Product>();
```

## Paso 7 — Infra: persistencia

1. Agregar `DbSet<Product>` en `PosgreSqlDbContext`
2. Crear migración:

```powershell
dotnet ef migrations add AddProduct --project Maxxa.Infra.EntityFramework --startup-project IAConector.Api --context PosgreSqlDbContext
```

## Paso 8 — Api: endpoints (por defecto)

Archivo: `Api/Endpoints/{Entidad}Endpoints.cs`

Patrón minimal API (ver `UserEndpoints.cs`):

- `GET api/v1/products/get_all/`
- `GET api/v1/products/get_by_id/{id}`
- `POST api/v1/products/create`
- `PUT api/v1/products/update`
- `DELETE api/v1/products/delete/{id}`

Registrar en `Program.cs`:

```csharp
app.MapProductEndpoints();
```

### Alternativa: Controllers MVC

Ver `Api/Controllers/UsersController.cs` (comentado). Descomente el controller y comente `MapUserEndpoints()` para evitar rutas duplicadas. `MapControllers()` ya está activo.

## Contrato JSON — snake_case obligatorio

Propiedades C# en PascalCase; **JSON de entrada/salida en `snake_case`** (`created_at`, `email`, etc.), igual que columnas PostgreSQL.

No desactivar ni omitir la configuración de `Program.cs` (`SnakeCaseLower` / `SnakeCaseNamingStrategy`). Detalle: [ARCHITECTURE.md — Serialización JSON](ARCHITECTURE.md#serialización-json--regla-obligatoria).

## Paso 9 — DI

No requiere registro manual. `AddApplicationServiceLayer()` registra `*Manager` y `*AppService` por convención.

## Checklist

- [ ] Entidad en Domain (Data Annotations `[Table]`, `[Key]`)
- [ ] DTOs + Validators FluentValidation + Manager + AppService en Application
- [ ] Mappings AutoMapper
- [ ] DbSet + migración EF
- [ ] Endpoints + registro en Program.cs
- [ ] (Si aplica) transacciones multi-entidad en Manager — ver `UserManager.CreateBatchWithAuditLogAsync`
- [ ] Probar en Swagger

 ## Transacciones multi-entidad

Cuando un caso de uso toca varias tablas, la lógica va en el **Manager** (no en el endpoint ni inyectando `IUnitOfWork` en Api):

```csharp
// UserManager.cs — ejemplo real del template
public Task<UserTransactionDemoResult> CreateBatchWithAuditLogAsync(CancellationToken cancellationToken = default) {
    return _unitOfWork.ExecuteInTransactionWithStrategyAsync(async () => {
        await _unitOfWork.Repository<User>().AddAsync(user, cancellationToken);
        await _unitOfWork.Repository<DataLog>().AddAsync(dataLog, cancellationToken);
        return new UserTransactionDemoResult { /* ... */ };
    }, cancellationToken);
}
```

Probar en Swagger (tag **Users**):

| Endpoint | Comportamiento |
|----------|----------------|
| `POST api/v1/users/transaction_demo/success` | Inserta 3 `User` + 1 `DataLog` en una transacción (commit) |
| `POST api/v1/users/transaction_demo/failure` | Inserta 2 `User` y lanza error → rollback total |

Patrón genérico:

```csharp
await _unitOfWork.ExecuteInTransactionWithStrategyAsync(async () => {
    await _unitOfWork.Repository<Order>().AddAsync(order);
    await _unitOfWork.Repository<OrderLine>().AddAsync(line);
    return order;
});
```

## Consultas rápidas con Dapper

Para listados, reportes o SQL optimizado, inyecte `IDapperRepository<T>` desde `Maxxa.Shared.Abstractions.Persistence`:

```csharp
private readonly IDapperRepository<User> _dapperRepository;

var (total, rows) = await _dapperRepository.QueryMultipleAsync<int, User>(sql, parameters);
```

El módulo **User** usa Dapper en `ListAsync` y `GetByIdAsync`; las escrituras (create/update/delete) usan EF vía `IUnitOfWork`.

Registrar en Api: `builder.Services.AddPersistenceDapper(connectionString);`

Las entidades deben tener `[Table("nombre_tabla", Schema = "api")]` para resolver schema/tabla en Dapper.

## Almacenamiento de archivos (S3)

Inyectar `IBlobStorage` (port) en AppService. Api registra `AddAmazonS3` que cablea el adapter S3.
