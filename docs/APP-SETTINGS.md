# Configuración de la aplicación (AppSettings)

Patrón de configuración del microservicio: el repositorio versiona el **catastro** de claves; los archivos con secretos son **locales** y están en `.gitignore`.

---

## Archivos de configuración

| Archivo | Propósito | ¿Subir a git? |
|---------|-----------|---------------|
| `appsettings.template.json` | Todas las claves posibles, sin datos sensibles | **Sí** |
| `appsettings.json` | Config base local (connection string, API keys) | **No** |
| `appsettings.Development.json` | Overrides de desarrollo | **No** |
| `appsettings.Production.json` | Overrides locales de producción | **No** — crear manual si lo necesitas |

### Primera configuración

```powershell
cd IAConector.Api
Copy-Item appsettings.template.json appsettings.json
Copy-Item appsettings.template.json appsettings.Development.json
```

Completar antes de ejecutar:

- `ConnectionStrings:DefaultConnection`
- `ApiKeys`
- `RegionalSettings:TimeZoneId` (default `America/Santiago`)
- `AmazonS3` (solo si generaste con `--s3`)
- `HealthChecks` (solo si generaste con `--healthcheck`)

En **producción**, usa variables de entorno o secret manager.

---

## API Key (opcional — desactivado por defecto)

El template incluye `ApiKeyMiddleware` para proteger endpoints con una clave en el header HTTP. **Viene comentado** en `Program.cs` — no bloquea peticiones hasta que lo actives.

### Activar el middleware

En `{Nombre}.Api/Program.cs`, descomenta (aprox. línea **131**):

```csharp
// Antes (desactivado):
//app.UseMiddleware<ApiKeyMiddleware>();

// Después (activado):
app.UseMiddleware<ApiKeyMiddleware>();
```

Colócalo **antes** de `LoggingMiddleware` y `CustomErrorHandlingMiddleware`.

Swagger ya incluye el esquema **ApiKey** con el header definido en `ServiceInfo.ApiKeyHeaderName`.

### Configuración en `appsettings.json`

El middleware lee la sección **`ApiKeys`** (ver `appsettings.template.json`):

```json
"ApiKeys": [
  "clave-cliente-a",
  "clave-cliente-b"
]
```

- Arreglo JSON: una o varias claves válidas.
- También puedes poner varias claves en un solo elemento separadas por `;` (ej. `"key1;key2"`).

### Header HTTP

```http
GET /api/users HTTP/1.1
X-API-KEY-MAXXA-MiServicio-BACKEND: tu-clave-aqui
```

El nombre del header está en `ServiceInfo.ApiKeyHeaderName` (se renombra con `-n` al generar).

### Rutas excluidas (sin API Key)

Por defecto:

- `/health`
- `/health-ui`
- `/api/Generate`

Para excluir más rutas, edita `_excludedRoutes` en `Api/Filters/ApiKeyMiddleware.cs`.
