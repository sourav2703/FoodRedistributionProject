using FluentValidation;
using FoodRedistribution.Application.DTOs.Auth;

namespace FoodRedistribution.Application.Validators;

public class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty().WithMessage("A refresh token is required.");
    }
}
