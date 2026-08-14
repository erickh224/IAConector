using FluentValidation.Results;

namespace IAConector.Application.Exceptions;

public class CustomValidationException : ApplicationException {

    public IDictionary<string, string[]> Errors { get; }

    public CustomValidationException() : base("Ha ocurrido uno o más errores de validación de datos.") {
        Errors = new Dictionary<string, string[]>();
    }

    public CustomValidationException(string valMessage) : base(valMessage) {
        Errors = new Dictionary<string, string[]>();
    }

    public CustomValidationException(IEnumerable<ValidationFailure> valFailures) : this() {
        Errors = valFailures.GroupBy(e => e.PropertyName, e => e.ErrorMessage).ToDictionary(p => p.Key, p => p.ToArray());
    }
}