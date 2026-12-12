using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace IAConector.Application.Services.Http;

public static class InboundHttpErrors {

    public static IApplicationBuilder UseInboundHttpErrors(this IApplicationBuilder app) {
        return app.UseExceptionHandler(new ExceptionHandlerOptions { ExceptionHandler = WriteStatusOnlyAsync });
    }

    private static Task WriteStatusOnlyAsync(HttpContext context) {
        var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        context.Response.StatusCode = error is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError;
        return Task.CompletedTask;
    }
}
