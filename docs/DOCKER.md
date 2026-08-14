# Docker y despliegue (GoCD)

El template incluye imagen de producción lista para pipelines CI/CD (GoCD, GitHub Actions, etc.) y un stack local con `docker compose`.

---

## Archivos

| Archivo | Propósito |
|---------|-----------|
| `Dockerfile` | Imagen multi-stage .NET 10 (`mcr.microsoft.com/dotnet/sdk:10.0` → `aspnet:10.0`) |
| `.dockerignore` | Contexto de build liviano (sin bin/obj/tests/docs) |
| `docker-compose.yml` | API + PostgreSQL para desarrollo local |
| `.env.example` | Variables para compose (copiar a `.env`) |

---

## Build de imagen (GoCD / CI)

```bash
docker build \
  --build-arg APP_VERSION="${GO_PIPELINE_LABEL:-1.0.0}" \
  -t "${DOCKER_REGISTRY}/maxxa-basic-template:${GO_PIPELINE_LABEL}" \
  .
```

Publicar:

```bash
docker push "${DOCKER_REGISTRY}/maxxa-basic-template:${GO_PIPELINE_LABEL}"
```

### Etapas del Dockerfile

1. **restore** — capas cacheables por `.csproj`
2. **build + publish** — solo `IAConector.Api` (sin proyecto Tests)
3. **final** — runtime `aspnet:8.0`, usuario no-root (`appuser`), puerto **8080**, `HEALTHCHECK` en `/health`

---

## Variables de entorno (producción)

ASP.NET Core lee configuración desde variables con doble guion bajo `__`:

| Variable | Requerida | Ejemplo |
|----------|-----------|---------|
| `ConnectionStrings__DefaultConnection` | **Sí** | `Server=pg.internal;Port=5432;Database=mi_servicio;User Id=app;Password=***;` |
| `ASPNETCORE_ENVIRONMENT` | No (default `Production` en imagen) | `Production` |
| `ASPNETCORE_URLS` | No (default `http://+:8080`) | `http://+:8080` |
| `HealthChecks__SelfUrlBase` | No | `http://localhost:8080/` |
| `ElasticApm__Enabled` | No (default `false`) | `true` |
| `ElasticApm__ServiceName` | Si APM activo | `MiServicio-backend` |
| `ApiKeys__0`, `ApiKeys__1`, … | Si activas API Key | claves en pipeline/secrets |

> **Secretos:** no incluir connection strings en la imagen. Inyectar en GoCD (Environment Variables / Vault) o en el manifiesto K8s/ECS.

---

## Health checks (orquestador)

| Probe | URL | Notas |
|-------|-----|-------|
| Liveness / Readiness | `GET /health` | JSON estándar HealthChecks UI |
| UI (solo dev) | `GET /health-ui` | Opcional en prod |

La imagen define `HEALTHCHECK` de Docker apuntando a `/health`. En Kubernetes:

```yaml
livenessProbe:
  httpGet:
    path: /health
    port: 8080
  initialDelaySeconds: 45
  periodSeconds: 30
readinessProbe:
  httpGet:
    path: /health
    port: 8080
  initialDelaySeconds: 15
  periodSeconds: 10
```

---

## Migraciones al arrancar

Cada pod ejecuta `MigrateAsync()` al startup. Con varias réplicas, EF Core serializa migraciones en PostgreSQL (un pod migra, los demás esperan). Ver [ARCHITECTURE.md — Migraciones al arrancar](ARCHITECTURE.md#migraciones-al-arrancar-kubernetes).

---

## Stack local (docker compose)

```bash
cp .env.example .env   # opcional — ajustar credenciales
docker compose up --build
```

| Servicio | URL |
|----------|-----|
| API / Swagger | http://localhost:8080/swagger |
| Health | http://localhost:8080/health |
| PostgreSQL | `localhost:5432` |

Detener y borrar volúmenes:

```bash
docker compose down -v
```

---

## Ejemplo pipeline GoCD (referencia)

```bash
#!/bin/bash
set -euo pipefail

IMAGE="${DOCKER_REGISTRY}/maxxa-basic-template"
TAG="${GO_PIPELINE_LABEL:-${GO_REVISION:-latest}}"

dotnet test IAConector.sln --configuration Release

docker build \
  --build-arg APP_VERSION="${TAG}" \
  -t "${IMAGE}:${TAG}" \
  -t "${IMAGE}:latest" \
  .

docker push "${IMAGE}:${TAG}"
docker push "${IMAGE}:latest"
```

Etapa de deploy (ECS/K8s/VM) — inyectar al menos:

```bash
ConnectionStrings__DefaultConnection="<secret-from-vault>"
```

---

## Solo imagen (sin compose)

Con PostgreSQL externo:

```bash
docker build -t maxxa/basic-template:local .

docker run --rm -p 8080:8080 \
  -e ConnectionStrings__DefaultConnection="Server=host.docker.internal;Port=5432;Database=backend_template_example;User Id=sa;Password=Admin123.;" \
  maxxa/basic-template:local
```

En Linux, reemplazar `host.docker.internal` por la IP del host o `--network host` según entorno.

---

## Troubleshooting

| Síntoma | Causa probable | Solución |
|---------|----------------|----------|
| Container exit al arrancar | Sin connection string | Definir `ConnectionStrings__DefaultConnection` |
| Health check failing | DB caída o migración lenta | Revisar logs; aumentar `start-period` |
| Puerto ocupado | Conflicto 8080/5432 | Cambiar `API_PORT` / `POSTGRES_PORT` en `.env` |
| Build lento | Cache invalidada | Mantener orden COPY `.csproj` antes de `COPY . .` |

---

## Tras `dotnet new maxxa-basic-net10`

Al generar un microservicio, renombra referencias en `Dockerfile` / `docker-compose` si cambiaste nombres de proyecto, o deja que el token del template pack los reemplace al sincronizar desde BasicTemplate.

Ver [TEMPLATE-MAINTENANCE.md](../../../../docs/TEMPLATE-MAINTENANCE.md) (mantenedores del repo `templates-net`).
