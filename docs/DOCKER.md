# Docker

IAConector está pensado para correr **directo en el PC** (con el instalador o `dotnet run`), porque el modo agente y
herdr necesitan la máquina real. Docker sirve para la base de datos y, si quieres, para correr solo el chat.

## Solo PostgreSQL (lo habitual)

```powershell
docker run -d --name iaconector-pg --restart unless-stopped `
  -e POSTGRES_USER=iaconector -e POSTGRES_PASSWORD=<elige-una-clave> -e POSTGRES_DB=iaconector `
  -p 5432:5432 postgres:16-alpine
```

## API en contenedor

| Archivo | Propósito |
|---------|-----------|
| `Dockerfile` | Imagen multi-stage .NET 10 (`sdk:10.0` → `aspnet:10.0`), puerto 8080 |
| `docker-compose.yml` | API + PostgreSQL |
| `.env.example` | Variables para compose (copiar a `.env`, que está en `.gitignore`) |

```powershell
Copy-Item .env.example .env   # ajustar credenciales
docker compose up --build     # API en http://localhost:8080
```

Dentro del contenedor **no** hay Claude Code ni herdr: funcionan el chat, los adjuntos, MCP remotos y el control de
acceso; no funcionan `/agente`, `/sesiones`, `/leer`, `/modo`, la delegación ni los temas del foro por sesión.

### Secretos

Compose no inyecta credenciales del bot ni de Claude. Pásalas como variables de entorno, nunca dentro de la imagen:

| Variable | Ejemplo |
|----------|---------|
| `ConnectionStrings__DefaultConnection` | `Host=postgres;Port=5432;Database=iaconector;Username=...;Password=...` |
| `Anthropic__ApiKey` | Tu llave |
| `Telegram__Enabled` / `Telegram__BotToken` / `Telegram__BotUsername` | Datos del bot |
| `ChatAccess__Owners__0__Channel` / `ChatAccess__Owners__0__ExternalUserId` | `Telegram` / tu `from.id` |

> No corras el contenedor y la API local a la vez con el mismo bot: Telegram responde 409 si hay dos instancias.
> El candado de instancia única vive en el sistema de archivos de cada uno, así que no ve al otro.

## Problemas comunes

| Síntoma | Causa probable |
|---------|----------------|
| El contenedor se cierra al arrancar | Falta `ConnectionStrings__DefaultConnection` |
| Puerto ocupado | Cambia `API_PORT` / `POSTGRES_PORT` en `.env` |
| `409 Conflict` de Telegram | Otra instancia del bot está corriendo |
