using IAConector.Application.Modules.Mcp;

namespace IAConector.Api.Endpoints;

/// <summary>
/// Endpoints que Linear (u otro authorization server) pega directo en el navegador del usuario:
/// no pueden mandar nuestro X-API-KEY, así que quedan excluidos del ApiKeyMiddleware. El único
/// "secreto" acá es el flowId, generado por /mcp connect y de un solo uso.
/// </summary>
public static class McpOAuthEndpoints {

    public static void MapMcpOAuthEndpoints(this IEndpointRouteBuilder endpoints) {
        var groupName = "McpOAuth";

        endpoints.MapGet("api/v1/mcp/oauth-callback", async (string? code, string? state, string? error, IMcpServerManager mcpServerManager, IMcpOAuthFlowCache flowCache, CancellationToken cancellationToken) => {
            if(string.IsNullOrEmpty(state)) {
                return Results.Text(BuildHtml("Link inválido", "Falta el parámetro state."), "text/html");
            }

            var flow = flowCache.Consume(state);
            if(flow == null) {
                return Results.Text(BuildHtml("Link vencido", "Este link ya se usó o venció. Pedí uno nuevo con /mcp connect &lt;nombre&gt;."), "text/html");
            }

            if(!string.IsNullOrEmpty(error)) {
                return Results.Text(BuildHtml("Conexión cancelada", $"{flow.ServerName}: {error}"), "text/html");
            }

            if(string.IsNullOrEmpty(code)) {
                return Results.Text(BuildHtml("Link inválido", "Falta el parámetro code."), "text/html");
            }

            var ok = await mcpServerManager.CompleteOAuthAuthorizationAsync(flow.ServerName, code, flow.CodeVerifier, flow.RedirectUri, cancellationToken);
            return ok
                ? Results.Text(BuildHtml("Listo", $"'{flow.ServerName}' quedó conectado. Ya puedes cerrar esta pestaña y volver a Telegram."), "text/html")
                : Results.Text(BuildHtml("No se pudo conectar", $"Fallo el intercambio del código con '{flow.ServerName}'. Revisa los logs del bot."), "text/html");
        }).WithTags(groupName).WithMetadata(new EndpointNameMetadata($"{groupName}_Callback"));
    }

    private static string BuildHtml(string title, string message) {
        return $"<!doctype html><html><head><meta charset=\"utf-8\"><title>{title}</title></head><body style=\"font-family:sans-serif;padding:2rem\"><h2>{title}</h2><p>{message}</p></body></html>";
    }
}
