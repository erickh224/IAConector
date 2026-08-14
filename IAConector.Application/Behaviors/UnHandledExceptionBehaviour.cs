using IAConector.Application.Exceptions;
using IAConector.Application.Services.Logger;
using MediatR;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Behaviors;
public class UnHandledExceptionBehaviour<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : IRequest<TResponse> {

    private readonly ILogger<TRequest> _logger;
    private readonly ILoggerAppService _loggerAppService;

    public UnHandledExceptionBehaviour(ILogger<TRequest> logger, ILoggerAppService loggerAppService) {
        _logger = logger;
        _loggerAppService = loggerAppService;
    }

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) {
        try {
            return await next();
        } catch(CustomValidationException) {
            throw;
        } catch(CustomFriendlyException) {
            throw;
        } catch(Exception vEx) {
            var vRequestName = typeof(TRequest).Name;
            _logger.LogError(vEx, "Error Request: Ha ocurrido un error para el request con nombre: {Name} {@vRequestName}", vRequestName, request);
            await _loggerAppService.WriteExceptionOnTable(vEx, vRequestName);
            throw;
        }
    }
}