using FluentValidation;
using IAConector.Application.Exceptions;
using MediatR;

namespace IAConector.Application.Behaviors;
public class ValidationBehaviour<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : IRequest<TResponse> {

    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public ValidationBehaviour(IEnumerable<IValidator<TRequest>> validators) {
        _validators = validators;
    }

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) {
        if(_validators.Any()) {
            var vContext = new ValidationContext<TRequest>(request);
            var vValidationResults = await Task.WhenAll(_validators.Select(p => p.ValidateAsync(vContext, cancellationToken)));
            var vErrorsDetected = vValidationResults.SelectMany(p => p.Errors).Where(p => p != null).ToList();
            if(vErrorsDetected.Count != 0) {
                throw new CustomValidationException(vErrorsDetected);
            }
        }
        return await next();
    }
}