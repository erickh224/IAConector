using System.Net;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Services.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace IAConector.Worker.Http;

/// <summary>
/// Callback que Linear (u otro authorization server) pega en el navegador del usuario. El único secreto es el flowId,
/// generado por /mcp connect y de un solo uso. Al consumirlo se suelta el puerto HTTP que el flow tenía abierto.
/// </summary>
public static class McpOAuthEndpoints {

    public static void MapMcpOAuthEndpoints(this IEndpointRouteBuilder endpoints) {
        var groupName = "McpOAuth";

        endpoints.MapGet("api/v1/mcp/oauth-callback", async (string? code, string? state, string? error, IMcpServerManager mcpServerManager, IMcpOAuthFlowCache flowCache, IInboundHttpGate httpGate, CancellationToken cancellationToken) => {
            if(string.IsNullOrEmpty(state)) {
                return Results.Text(BuildHtml("Link inválido", "Falta el parámetro state."), "text/html");
            }

            var flow = flowCache.Consume(state);
            if(flow == null) {
                return Results.Text(BuildHtml("Link vencido", "Este link ya se usó o venció. Pide uno nuevo con /mcp connect <nombre>."), "text/html");
            }

            httpGate.Release(IMcpOAuthFlowCache.HttpGateKey(state));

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
        var safeTitle = WebUtility.HtmlEncode(title);
        var safeMessage = WebUtility.HtmlEncode(message);
        return $"<!doctype html><html><head><meta charset=\"utf-8\"><title>{safeTitle}</title></head><body style=\"font-family:sans-serif;padding:2rem\"><h2>{safeTitle}</h2><p>{safeMessage}</p></body></html>";
    }
}
