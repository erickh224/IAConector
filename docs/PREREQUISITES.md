# Prerrequisitos (.NET 10)

Guía para equipos en **Windows, macOS o Linux**. Si vienes de **Python** u otro stack, no necesitas dominar .NET de entrada — solo instalar lo de abajo y ejecutar el microservicio.

> Para **generar** un proyecto nuevo con `dotnet new`, ver el repositorio [templates-net](https://github.com/MasAval/templates-net) → [docs/TEMPLATE-USAGE.md](../../../../docs/TEMPLATE-USAGE.md).

---

## Obligatorios

| Herramienta | Versión mínima | Para qué | Verificar |
|-------------|----------------|----------|-----------|
| **.NET SDK** | 10.0 | Compilar y ejecutar este template | `dotnet --version` |
| **PostgreSQL** | 14+ | Base de datos del microservicio | `psql --version` o Docker |
| **Git** | 2.x | Clonar template pack y tu repo | `git --version` |

Para generar microservicios nuevos: [templates-net — TEMPLATE-USAGE.md](../../../../docs/TEMPLATE-USAGE.md).

El proyecto incluye `global.json` que fija el SDK **10.0.x** (con `rollForward`).

---

## Editor / IDE (elige uno)

| Opción | Ideal si… | Notas |
|--------|-----------|-------|
| **Visual Studio 2026 Community** | Windows, IDE completo con depurador integrado | **Requerido** para abrir la solución en Visual Studio (.NET 10 usa MSBuild 18) |
| **Visual Studio Code / Cursor** | Windows / Mac / Linux | Con **C# Dev Kit** — funciona con `dotnet` CLI |
| **Visual Studio 2022** | — | **No abre** proyectos .NET 10 (MSBuild 17 vs SDK 10). Usa VS 2026 o Cursor |

### Visual Studio 2026 (Windows)

```powershell
winget install Microsoft.VisualStudio.Community --version 18.6.2
```

En el instalador, marca:
- **ASP.NET and web development**
- **.NET desktop development**

> **Importante:** El SDK .NET 10.0.300+ requiere **MSBuild 18** (VS 2026). Si abres el proyecto en VS 2022 verás *"The SDK Microsoft.NET.Sdk.Web specified could not be found"*. La CLI (`dotnet build`) sí funciona sin VS.

### Extensión C# (VS Code o Cursor)

1. Extensiones → **C# Dev Kit** (Microsoft).
2. Opcional: **REST Client** o **Thunder Client** para probar APIs.

### Primera vez en .NET (equivalentes rápidos)

| Python | .NET en este template |
|--------|------------------------|
| `pip install` | `dotnet restore` |
| `python app.py` | `dotnet run --project MiServicio.Api` |
| `requirements.txt` | archivos `.csproj` + NuGet + `Directory.Build.props` |
| `.env` | `appsettings.json` (local, no se sube a git) |
| FastAPI routers | Minimal APIs en `Endpoints/` |

---

## Opcionales

| Herramienta | Cuándo |
|-------------|--------|
| **Docker Desktop** | PostgreSQL local sin instalar Postgres nativo |
| **Docker + Compose** | Stack API + PostgreSQL y build para GoCD — [DOCKER.md](DOCKER.md) |
| **AWS CLI** | Solo si usas `--s3` |
| **dotnet-ef** | Crear/aplicar migraciones EF Core 10 |

---

## Instalar .NET 10 SDK

### Windows

```powershell
winget install Microsoft.DotNet.SDK.10
```

O descarga: https://dotnet.microsoft.com/download/dotnet/10.0

### macOS

```bash
brew install dotnet
# o descarga directa 10.0.x desde dotnet.microsoft.com
```

### Linux (Ubuntu/Debian)

```bash
wget https://dot.net/v1/dotnet-install.sh -O dotnet-install.sh
chmod +x dotnet-install.sh
./dotnet-install.sh --channel 10.0
echo 'export DOTNET_ROOT=$HOME/.dotnet' >> ~/.bashrc
echo 'export PATH=$PATH:$HOME/.dotnet' >> ~/.bashrc
source ~/.bashrc
```

Verifica: `dotnet --version` → debe mostrar `10.0.x`.

---

## PostgreSQL local (Docker)

Opción A — **stack completo** (API + PostgreSQL):

```bash
cp .env.example .env
docker compose up --build
```

Ver [DOCKER.md](DOCKER.md).

Opción B — **solo PostgreSQL**:

```bash
docker run -d --name maxxa-pg \
  -e POSTGRES_USER=sa \
  -e POSTGRES_PASSWORD=Admin123. \
  -e POSTGRES_DB=backend_template_example \
  -p 5432:5432 postgres:16
```

---

## EF Core CLI (migraciones)

```bash
dotnet tool install --global dotnet-ef
dotnet ef --version
```

**Primera migración (CLI):**

```bash
dotnet ef migrations add Initial --project Maxxa.Infra.EntityFramework --startup-project IAConector.Api --context PosgreSqlDbContext
```

**Package Manager Console (Visual Studio):**

```powershell
Add-Migration Initial -Context PosgreSqlDbContext -Project Maxxa.Infra.EntityFramework -StartupProject IAConector.Api
```

> El proyecto Api incluye `Microsoft.EntityFrameworkCore.Design` para que PMC y `dotnet ef` funcionen con el startup project correcto.

Compatible con **EF Core 10** (paquetes en `Directory.Build.props`).

---

## Verificar entorno

```bash
dotnet --version          # 10.0.x
dotnet --list-sdks        # debe incluir 10.0.x
cd MiServicio              # o la raíz del template
dotnet restore
dotnet build
dotnet test
```

---

## Diferencias respecto a la plantilla .NET 8

| Aspecto | .NET 8 (`maxxa-basic`) | .NET 10 (`maxxa-basic-net10`) |
|---------|------------------------|-------------------------------|
| TFM | `net8.0` | `net10.0` |
| EF Core | 8.x | 10.x |
| Swashbuckle | 6.x | 10.x (OpenAPI 2.x) |
| Visual Studio | 2022 | **2026** (para abrir solución) |
| Docker base | `mcr.microsoft.com/dotnet/aspnet:8.0` | `aspnet:10.0` |

---

## Solución de problemas

| Problema | Solución |
|----------|----------|
| `dotnet` no reconocido | Reinstalar SDK 10 y reiniciar terminal |
| VS 2022: SDK `Microsoft.NET.Sdk.Web` no encontrado | Usar **Visual Studio 2026** o Cursor + `dotnet build` |
| `dotnet-ef` no encontrado | `dotnet tool install --global dotnet-ef` |
| Error conexión PostgreSQL | Contenedor activo en puerto 5432 |
| Migraciones fallan | Revisar `ConnectionStrings:DefaultConnection` (host, puerto, usuario, BD). El esquema `api` se aplica en código (`PostgreSqlOptionsConfigurator`) |
| `42P07: relation "efmigrationshistory" already exists` | La tabla ya existe en esquema `api`; el template la detecta correctamente. Si persiste tras recrear migraciones, ejecutar `DROP TABLE IF EXISTS api.efmigrationshistory;` en una BD de desarrollo |
| PMC: `doesn't reference Microsoft.EntityFrameworkCore.Design` | Usar `-Project Maxxa.Infra.EntityFramework` y startup Api; el paquete Design ya está en Api |
| `NETSDK1064` / falta `project.assets.json` | Cerrar VS, ejecutar `dotnet restore MiServicio.sln` en terminal y volver a abrir |
| Restore en VS se queda colgado | Usar `dotnet restore` por CLI (más fiable que el botón de VS) |
| VS 2022 y plantilla .NET 10 | Requiere SDK 10 instalado; para mejor soporte usar **Visual Studio 2026** o Cursor + `dotnet build` |
| NuGet restore lento | Revisar proxy/VPN; deshabilitar fuente offline en VS: Herramientas → Opciones → NuGet → Orígenes |
| VS Code no encuentra proyectos | Abrir carpeta con el `.sln`, instalar C# Dev Kit |
