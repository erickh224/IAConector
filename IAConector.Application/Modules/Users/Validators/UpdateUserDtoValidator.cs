using FluentValidation;
using IAConector.Application.Modules.Users.Dtos;
using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Users.Validators;

public class UpdateUserDtoValidator : AbstractValidator<UpdateUserDto> {
    public UpdateUserDtoValidator() {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage(string.Format(ToolMessages.StaticDataAnnotations.InvalidField, "Id"));
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(string.Format(ToolMessages.StaticDataAnnotations.Required, "Name"))
            .MaximumLength(200).WithMessage(string.Format(ToolMessages.StaticDataAnnotations.MaxLength, "Name", 200));
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage(string.Format(ToolMessages.StaticDataAnnotations.Required, "Email"))
            .MaximumLength(256).WithMessage(string.Format(ToolMessages.StaticDataAnnotations.MaxLength, "Email", 256))
            .Matches(ToolMessages.StaticDataAnnotations.RegularExpressionValidEmail)
            .WithMessage(string.Format(ToolMessages.StaticDataAnnotations.ErrorMessageValidEmail, "Email"));
    }
}