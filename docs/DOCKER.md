# Docker (opcional)

IAConector está pensado para correr **directo en el PC** (con el instalador o `dotnet run`), porque el modo agente y herdr necesitan
la máquina real. No hace falta Docker para nada: la base es un archivo SQLite que la API crea sola. Un contenedor
solo sirve si quieres correr el chat aislado.

## API en contenedor

| Archivo | Propósito |
|---------|-----------|
| `Dockerfile` | Imagen multi-stage .NET 10 (`sdk:10.0` → `aspnet:10.0`), puerto 8080, base en `/data/iaconector.db` |
| `docker-compose.yml` | La API con un volumen `iaconector_data` montado en `/data`, para que la base sobreviva al contenedor |
| `.env.example` | Variables para compose (copiar a `.env`, que está en `.gitignore`) |

```powershell
Copy-Item .env.example .env
docker compose up --build
```

Con Telegram por polling (lo normal) la API no escucha en ningún puerto. El 8080 se abre solo con un webhook
habilitado o mientras `/mcp connect` espera su respuesta. Dentro del contenedor escucha en `0.0.0.0` (`Http__BindAddress`),
porque si no el puerto publicado no llegaría; fuera de Docker el valor por defecto es `127.0.0.1`.

Dentro del contenedor **no** hay Claude Code ni herdr: funcionan el chat, los adjuntos, MCP remotos y el control de
acceso; no funcionan `/agente`, `/sesiones`, `/leer`, `/modo`, la delegación ni los temas del foro por sesión.

### Secretos

Compose no inyecta credenciales del bot ni de Claude. Pásalas como variables de entorno, nunca dentro de la imagen:

| Variable | Ejemplo |
|----------|---------|
| `Anthropic__ApiKey` | Tu llave |
| `Telegram__Enabled` / `Telegram__BotToken` / `Telegram__BotUsername` | Datos del bot |
| `ChatAccess__Owners__0__Channel` / `ChatAccess__Owners__0__ExternalUserId` | `Telegram` / tu `from.id` |

> No corras el contenedor y la API local a la vez con el mismo bot: Telegram responde 409 si hay dos instancias.
> El candado de instancia única vive en el sistema de archivos de cada uno, así que no ve al otro.

## Problemas comunes

| Síntoma | Causa probable |
|---------|----------------|
| La base se pierde al recrear el contenedor | Falta el volumen en `/data` (`docker run -v iaconector-data:/data ...`) |
| Puerto ocupado | Cambia `API_PORT` en `.env` |
| `409 Conflict` de Telegram | Otra instancia del bot está corriendo |
