using System.Net;
using IAConector.Application.Exceptions;

namespace IAConector.Api.Filters;

public class CustomErrorHandlingMiddleware {
    private readonly RequestDelegate _next;
    private readonly ILogger<CustomErrorHandlingMiddleware> _logger;

    public CustomErrorHandlingMiddleware(RequestDelegate next, ILogger<CustomErrorHandlingMiddleware> logger) {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext httpContext) {
        try {
            await _next(httpContext);

        } catch(Exception ex) {
            await HandleExceptionAsync(httpContext, ex);
        }

        if(!httpContext.Response.HasStarted) {
            switch(httpContext.Response.StatusCode) {
                case 401:
                    httpContext.Response.ContentType = "application/json";
                    var unauthorizedResponse = new ErrorException {
                        Code = 401,
                        Title = "No autorizado",
                        Message = "Acceso no autorizado. Por favor, inicia sesión."
                    };
                    _logger.LogWarning("[Middleware] Acceso no autorizado (401): {@Error}", unauthorizedResponse);
                    await httpContext.Response.WriteAsJsonAsync(unauthorizedResponse);
                    break;

                case 403:
                    httpContext.Response.ContentType = "application/json";
                    var forbiddenResponse = new ErrorException {
                        Code = 403,
                        Title = "Prohibido",
                        Message = "Acceso prohibido. No tienes los permisos necesarios."
                    };
                    _logger.LogWarning("[Middleware] Acceso prohibido (403): {@Error}", forbiddenResponse);
                    await httpContext.Response.WriteAsJsonAsync(forbiddenResponse);
                    break;
            }
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception) {
        ErrorException exMessage;

        if(exception is CustomFriendlyException) {
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = 400;
            exMessage = new ErrorException { Title = "Validación de datos", Message = exception.Message, Code = 400 };
            _logger.LogWarning("[Middleware] Validación de datos (400): {@Error}", exMessage);
            await context.Response.WriteAsJsonAsync(exMessage);
            return;
        }

        if(exception is CustomValidationException) {
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = 400;
            var vException = (CustomValidationException)exception;

            if(vException?.Errors != null) {
                exMessage = new ErrorException { Title = "Validación de datos", Message = vException.Message, Detail = vException.Errors, Code = 400 };
                _logger.LogWarning("[Middleware] Validación de datos (400): {@Error}", exMessage);
                await context.Response.WriteAsJsonAsync(exMessage);
                return;
            }
            else {
                exMessage = new ErrorException { Title = "Validación de datos", Message = exception.Message, Code = 400 };
                _logger.LogWarning("[Middleware] Validación de datos (400): {@Error}", exMessage);
                await context.Response.WriteAsJsonAsync(exMessage);
                return;
            }
        }

        if(exception is CustomUnauthorizedException) {
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            exMessage = new ErrorException { Title = "No autorizado", Message = exception.Message, Code = 401 };
            _logger.LogWarning("[Middleware] No autorizado (401): {@Error}", exMessage);
            await context.Response.WriteAsJsonAsync(exMessage);
            return;
        }

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
        exMessage = new ErrorException {
            Title = "Ocurrió un error inesperado.",
            Message = exception.Message,
            Code = (int)HttpStatusCode.InternalServerError
        };
        _logger.LogError("[Middleware] Ocurrió un error inesperado. (500): {@Error}", exMessage);
        await context.Response.WriteAsJsonAsync(exMessage);
        return;
    }
}

public class ErrorException {
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public IDictionary<string, string[]>? Detail { get; set; }
    public int Code { get; set; }
}