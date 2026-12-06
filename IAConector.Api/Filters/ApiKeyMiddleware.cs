using IAConector.Domain.Tools;

namespace IAConector.Api.Filters;

public class ApiKeyMiddleware {

    private readonly RequestDelegate _next;
    private readonly List<string> _apiKeys;
    private readonly string _apiKeyHeaderName = ServiceInfo.ApiKeyHeaderName;
    private readonly List<string> _excludedRoutes;

    public ApiKeyMiddleware(RequestDelegate next, IConfiguration configuration, IWebHostEnvironment environment) {
        _next = next;

        _apiKeys = configuration
            .GetSection("ApiKeys")
            .Get<List<string>>()
            ?.SelectMany(k => k.Split(';', StringSplitOptions.RemoveEmptyEntries))
            .ToList() ?? new List<string>();

        _excludedRoutes = BuildExcludedRoutes(environment);
    }

    /// <summary>
    /// Rutas que no pasan por la API key. Cada exclusión necesita su propia autenticación:
    /// no se excluye nada "porque molesta".
    /// </summary>
    private static List<string> BuildExcludedRoutes(IWebHostEnvironment environment) {
        var routes = new List<string> {
            "/api/Generate",
            "/health",
            "/health-ui",
            // Los servidores de Telegram, WhatsApp y Google Chat no pueden mandar un header propietario:
            // con la API key activa devolverían 401 y los mensajes se perderían sin síntoma visible.
            // Cada canal se autentica con su propio mecanismo: WebhookSecretToken (Telegram),
            // firma HMAC con AppSecret (WhatsApp) y JWT del request (Google Chat).
            "/api/v1/webhooks",
            // El navegador del usuario llega acá redirigido por Linear (u otro AS): no manda nuestro
            // header. Se protege con el flowId de un solo uso (state de OAuth), no con la API key.
            "/api/v1/mcp/oauth-callback"
        };

        // Swagger sólo se abre en desarrollo. En productivo sigue detrás de la API key
        // (o directamente no debería publicarse).
        if(environment.IsDevelopment()) {
            routes.Add("/swagger");
        }

        return routes;
    }

    public async Task InvokeAsync(HttpContext context) {
        var path = context.Request.Path.Value;

        if(IsExcluded(path)) {
            await _next(context);
            return;
        }

        if(!context.Request.Headers.TryGetValue(_apiKeyHeaderName, out var extractedApiKey)) {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync("API Key is missing");
            return;
        }

        if(string.IsNullOrEmpty(extractedApiKey) || !_apiKeys.Contains(extractedApiKey!)) {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsync("Invalid API Key");
            return;
        }

        await _next(context);
    }

    /// <summary>
    /// Compara por segmento completo: <c>/health</c> excluye <c>/health/ready</c> pero no <c>/healthcheck</c>.
    /// Un <c>StartsWith</c> pelado dejaría pasar rutas que sólo comparten prefijo de texto.
    /// </summary>
    private bool IsExcluded(string? path) {
        if(string.IsNullOrEmpty(path)) {
            return false;
        }

        foreach(var route in _excludedRoutes) {
            if(path.Equals(route, StringComparison.OrdinalIgnoreCase)) {
                return true;
            }
            if(path.StartsWith(route + "/", StringComparison.OrdinalIgnoreCase)) {
                return true;
            }
        }

        return false;
    }
}
