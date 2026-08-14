using IAConector.Application.Exceptions;
using IAConector.Application.Services.Logger;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace IAConector.Api.Filters;

public class CustomExceptionBehaviour : ExceptionFilterAttribute {

    private readonly ILoggerAppService _loggerAppService;
    private readonly Serilog.ILogger _logger;

    public CustomExceptionBehaviour(ILoggerAppService loggerAppService, Serilog.ILogger logger) {
        _loggerAppService = loggerAppService;
        _logger = logger;
    }

    public override void OnException(ExceptionContext context) {
        if(context.Exception is CustomFriendlyException) {
            var exception = new ErrorException { Title = "Validación de datos", Message = context.Exception.Message, Code = 400 };
            _logger.Warning("Error Validación de datos", exception);
            context.Result = new ObjectResult(exception) {
                StatusCode = 400
            };
            context.ExceptionHandled = true;
        }
        else if(context.Exception is CustomValidationException) {
            var vException = (CustomValidationException)context.Exception;
            if(vException?.Errors != null) {
                var exception = new ErrorException { Title = "Validación de datos", Message = vException.Message, Detail = vException.Errors, Code = 400 };
                context.Result = new ObjectResult(exception) {
                    StatusCode = 400
                };
                _logger.Warning("Error Validación de datos", exception);
            }
            else {
                var exception = new ErrorException { Title = "Validación de datos", Message = context.Exception.Message, Code = 400 };
                _logger.Warning("Error Validación de datos", exception);
                context.Result = new ObjectResult(exception) {
                    StatusCode = 400
                };
            }
            context.ExceptionHandled = true;
        }
        else if(context.Exception is CustomNotFoundException) {
            var exception = new ErrorException { Title = "No encontrado", Message = context.Exception.Message, Code = 404 };
            context.Result = new NotFoundObjectResult(exception);
            context.ExceptionHandled = true;
            _logger.Warning("Error No encontrado", exception);
        }
        else if(context.Exception is CustomUnauthorizedException) {
            var exception = new ErrorException { Title = "No autorizado", Message = context.Exception.Message, Code = 401 };
            context.Result = new ObjectResult(exception);
            context.ExceptionHandled = true;
            _logger.Warning("Error No autorizado", exception);
        }
        else if(context.Exception is CustomForbiddenException) {
            var exception = new ErrorException { Title = "Prohibido", Message = context.Exception.Message, Code = 403 };
            context.Result = new ObjectResult(exception);
            context.ExceptionHandled = true;
            _logger.Warning("Error Prohibido", exception);
        }

        else if(context.Exception is Exception) {
            var message = $"Ha ocurrido un error inesperado en el servidor cod-[{Guid.NewGuid()}]: {context.Exception.Message}";
            _logger.Error(message, context.Exception);
            _loggerAppService.WriteExceptionOnTable(new Exception(message, context.Exception), nameof(CustomExceptionBehaviour)).Wait();
            context.Result = new ObjectResult(new ErrorException { Title = "Internal Server Error", Message = message, Code = 500 }) {
                StatusCode = 500
            };
            context.ExceptionHandled = true;
        }
    }
}