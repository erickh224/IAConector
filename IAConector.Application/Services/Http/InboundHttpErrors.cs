using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace IAConector.Application.Services.Http;

/// <summary>
/// Un error sin atrapar en una ruta HTTP se responde solo con su código, sin cuerpo. Sin esto, en Development ASP.NET
/// le muestra la página de excepción (traza, rutas de la máquina, headers) a cualquiera que llame un webhook, por
/// ejemplo con un cuerpo de más de 1 MB.
/// </summary>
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
