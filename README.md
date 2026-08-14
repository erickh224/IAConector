# Maxxa Basic Template (.NET 10)

Plantilla base para microservicios Maxxa con arquitectura en capas, contratos compartidos (`Maxxa.Shared.Abstractions`) y adapters de infraestructura intercambiables.

## Estructura

```
IAConector.sln
├── IAConector.Api              → Composition root (HTTP, DI, Swagger)
├── IAConector.Application      → Casos de uso (Manager, AppService)
├── IAConector.Domain           → Entidades y reglas puras
├── Maxxa.Shared.Abstractions            → Ports (IUnitOfWork, IBlobStorage, specs)
├── Maxxa.Infra.EntityFramework          → Adapter PostgreSQL + EF Core
├── Maxxa.Infra.Dapper                   → Consultas SQL rápidas (reads)
├── Maxxa.Infra.AmazonS3                 → Adapter almacenamiento S3 (opcional al generar)
├── Maxxa.Infra.HealthCheck              → Health checks PostgreSQL + UI (infra compartida)
└── IAConector.Tests            → Pruebas unitarias (xUnit + Moq)
```

## Inicio rápido

### Prerrequisitos

Ver [docs/PREREQUISITES.md](docs/PREREQUISITES.md) — requiere **.NET 10 SDK** y **Visual Studio 2026** (no VS 2022).

### Después de `dotnet new` (importante para Visual Studio)

Antes de abrir la solución en Visual Studio, restaura paquetes por terminal:

```powershell
cd MiServicio
dotnet restore MiServicio.sln
```

Si abres VS sin `dotnet restore`, verás errores `NETSDK1064` (falta `project.assets.json`). El restore desde VS a veces se cuelga; la CLI es más fiable.

### Ejecutar localmente

Copia el catastro a archivos locales (solo la primera vez):

```powershell
cd IAConector.Api
Copy-Item appsettings.template.json appsettings.json -ErrorAction SilentlyContinue
Copy-Item appsettings.template.json appsettings.Development.json -ErrorAction SilentlyContinue
# Completar ConnectionStrings, ApiKeys, etc. — no commitear esos archivos
```

```powershell
dotnet restore IAConector.sln
dotnet build IAConector.sln
dotnet test IAConector.sln
dotnet run --project IAConector.Api
```

Swagger: `https://localhost:<puerto>/swagger`

### Docker (local o GoCD)

```powershell
cp .env.example .env   # opcional
docker compose up --build
# Swagger: http://localhost:8080/swagger
```

Solo imagen (CI/GoCD): `docker build -t maxxa/basic-template:latest .`

Guía completa: [docs/DOCKER.md](docs/DOCKER.md).

**API Key:** incluida pero **desactivada** por defecto. Ver [docs/APP-SETTINGS.md](docs/APP-SETTINGS.md).

### Generar un nuevo microservicio

Esta carpeta es la **plantilla** `maxxa-basic-net10`. Para instalarla y generar proyectos:

- Repositorio: https://github.com/MasAval/templates-net
- Guía de uso: [docs/TEMPLATE-USAGE.md](../../../../docs/TEMPLATE-USAGE.md)
- Playbook IA: [docs/AI-SCAFFOLD-WORKFLOW.md](../../../../docs/AI-SCAFFOLD-WORKFLOW.md)

```bash
git clone https://github.com/MasAval/templates-net.git
cd templates-net
dotnet new install ./MaxxaTemplatePack/templates/basic-net10 --force
dotnet new maxxa-basic-net10 -n MiServicio -o ./MiServicio
dotnet new maxxa-basic-net10 -n MiServicioDocs -o ./MiServicioDocs --s3   # S3 opcional
```

> Para .NET 8, usa la plantilla hermana `maxxa-basic` en `templates/basic-net8`.

## Pruebas unitarias

```powershell
dotnet test IAConector.sln
```

Guía completa: [docs/UNIT-TESTING.md](docs/UNIT-TESTING.md).

## Estilo de código

```powershell
dotnet format IAConector.sln whitespace
```

Ver [docs/CODE-STYLE.md](docs/CODE-STYLE.md).

## Documentación técnica

| Documento | Contenido |
|-----------|-----------|
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Capas, dependencias, ports vs adapters |
| [docs/CRUD-GUIDE.md](docs/CRUD-GUIDE.md) | Cómo crear un módulo CRUD paso a paso |
| [docs/PREREQUISITES.md](docs/PREREQUISITES.md) | .NET 10 SDK, VS 2026, PostgreSQL |
| [docs/APP-SETTINGS.md](docs/APP-SETTINGS.md) | Catastro de configuración y API Key |
| [docs/UNIT-TESTING.md](docs/UNIT-TESTING.md) | Pruebas unitarias |
| [docs/CODE-STYLE.md](docs/CODE-STYLE.md) | Formato y convenciones |
| [docs/DOCKER.md](docs/DOCKER.md) | Dockerfile, compose, GoCD |

Documentación de **plantillas** (uso, mantenimiento, publicación): carpeta `docs/` en la raíz del repo [templates-net](https://github.com/MasAval/templates-net).

## Módulo de referencia

El template incluye el módulo **User** como ejemplo CRUD completo y demostración de **transacciones multi-entidad** (`UserManager` + endpoints `transaction_demo/*`).

## Reglas de arquitectura

1. **Application no referencia `Maxxa.Infra.*`**
2. **Api** es el único composition root (`AddPersistencePostgreSql`, `AddAmazonS3`)
3. Contratos en **Maxxa.Shared.Abstractions**; implementaciones en **Maxxa.Infra.***
4. Módulos de negocio en `Application/Modules/{Entidad}/`
5. **JSON API en `snake_case`** — ver [ARCHITECTURE.md](docs/ARCHITECTURE.md#serialización-json--regla-obligatoria)
6. **Endpoints por defecto**; Controllers opcionales
7. **Docker** — ver [DOCKER.md](docs/DOCKER.md)
