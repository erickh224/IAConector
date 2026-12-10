using System.Text;
using System.Text.Json;
using IAConector.Api.Services.Chat;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Infra.GoogleChat.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Endpoints;

public static class ChatWebhookEndpoints {

    public static void MapChatWebhookEndpoints(this IEndpointRouteBuilder endpoints) {
        var groupName = "ChatWebhooks";

        endpoints.MapMethods("api/v1/webhooks/whatsapp", ["GET", "POST"], async (HttpContext httpContext, IChatInboundAdapterProvider adapterProvider, IChatAssistantAppService chatAssistantAppService, ChatWebhookBackgroundProcessor backgroundProcessor) => {
            var request = await BuildWebhookRequestAsync(httpContext);
            var adapter = adapterProvider.GetAdapter(ChatChannel.WhatsApp);
            var result = await adapter.ParseWebhookAsync(request, httpContext.RequestAborted);

            if(result.IsVerificationChallenge) return Results.Text(result.VerificationChallenge ?? string.Empty);
            if(!result.IsValid) return Results.Unauthorized();

            foreach(var message in result.Messages) {
                await backgroundProcessor.EnqueueAsync(message, httpContext.RequestAborted);
            }

            return Results.Ok();
        }).WithTags(groupName).WithMetadata(new EndpointNameMetadata($"{groupName}_WhatsApp"));

        endpoints.MapPost("api/v1/webhooks/google-chat", async (HttpContext httpContext, IChatInboundAdapterProvider adapterProvider, IChatAssistantAppService chatAssistantAppService, IOptions<GoogleChatOptions> googleChatOptions) => {

            var request = await BuildWebhookRequestAsync(httpContext);
            var adapter = adapterProvider.GetAdapter(ChatChannel.GoogleChat);
            var result = await adapter.ParseWebhookAsync(request, httpContext.RequestAborted);

            if(!result.IsValid) {
                return Results.Unauthorized();
            }

            if(result.Messages.Count == 0) {
                return Results.Ok();
            }

            OutboundChatMessage? lastReply = null;
            foreach(var message in result.Messages) {
                lastReply = await chatAssistantAppService.HandleInboundAsync(message, httpContext.RequestAborted);
            }

            if(googleChatOptions.Value.UseSynchronousReplies && lastReply != null) {
                return Results.Json(new { text = lastReply.Text });
            }

            return Results.Ok();
        }).WithTags(groupName).WithMetadata(new EndpointNameMetadata($"{groupName}_GoogleChat"));

        endpoints.MapPost("api/v1/webhooks/telegram", async (HttpContext httpContext, IChatInboundAdapterProvider adapterProvider, ChatWebhookBackgroundProcessor backgroundProcessor) => {
            var request = await BuildWebhookRequestAsync(httpContext);
            var adapter = adapterProvider.GetAdapter(ChatChannel.Telegram);
            var result = await adapter.ParseWebhookAsync(request, httpContext.RequestAborted);

            if(!result.IsValid) {
                return Results.Unauthorized();
            }

            foreach(var message in result.Messages) {
                await backgroundProcessor.EnqueueAsync(message, httpContext.RequestAborted);
            }

            return Results.Ok();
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
