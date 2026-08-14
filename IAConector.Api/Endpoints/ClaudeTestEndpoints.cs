using IAConector.Application.Exceptions;
using IAConector.Application.Modules.ClaudeTest;
using IAConector.Application.Modules.ClaudeTest.Dtos;

namespace IAConector.Api.Endpoints;

public static class ClaudeTestEndpoints {

    public static void MapClaudeTestEndpoints(this IEndpointRouteBuilder endpoints) {
        const string groupName = "ClaudeTest";
        endpoints.MapPost("api/v1/claude/test", async (IClaudeTestAppService claudeTestAppService, TestClaudeRequestDto model, CancellationToken cancellationToken) => {
            if(model == null) {
                throw new CustomFriendlyException("No existen parámetros para la ejecución de este endpoint, verifique e intente nuevamente");
            }
            return Results.Ok(await claudeTestAppService.AskAsync(model, cancellationToken));
        })
        .WithTags(groupName)
        .WithMetadata(new EndpointNameMetadata($"{groupName}_Ask"))
        .WithSummary("Prueba de conexión con Claude")
        .WithDescription("Envía un prompt a la API de Anthropic y devuelve la respuesta. Requiere Anthropic:ApiKey en appsettings.");
    }
}
