using System.Text;
using IAConector.Infra.Telegram;
using IAConector.Abstractions.Chat.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace IAConector.Worker.Http;

public static class ChatWebhookEndpoints {

    public static void MapChatWebhookEndpoints(this IEndpointRouteBuilder endpoints) {
        var groupName = "ChatWebhooks";

        endpoints.MapPost("api/v1/webhooks/telegram", async (HttpContext httpContext, TelegramInboundAdapter adapter, ITelegramUpdateSink updateSink) => {
            var request = await BuildWebhookRequestAsync(httpContext);
            return await adapter.DispatchWebhookAsync(request, updateSink, httpContext.RequestAborted) switch {
                TelegramWebhookOutcome.Rejected => Results.Unauthorized(),
                TelegramWebhookOutcome.Malformed => Results.BadRequest(),
                _ => Results.Ok()
            };
        }).WithTags(groupName).WithMetadata(new EndpointNameMetadata($"{groupName}_Telegram"));
    }

    private static async Task<InboundWebhookRequest> BuildWebhookRequestAsync(HttpContext httpContext) {
        httpContext.Request.EnableBuffering();
        using var reader = new StreamReader(httpContext.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var rawBody = await reader.ReadToEndAsync(httpContext.RequestAborted);
        httpContext.Request.Body.Position = 0;

        var headers = httpContext.Request.Headers
            .ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);

        var query = httpContext.Request.Query
            .ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.OrdinalIgnoreCase);

        return new InboundWebhookRequest {
            HttpMethod = httpContext.Request.Method,
            QueryParameters = query,
            RawBody = rawBody,
            Headers = headers
        };
    }
}
