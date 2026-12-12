using FluentValidation;
using FoodRedistribution.Application.DTOs.Admin;

namespace FoodRedistribution.Application.Validators;

public class RejectAccountRequestValidator : AbstractValidator<RejectAccountRequest>
{
    public RejectAccountRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("A rejection reason is required.")
            .MaximumLength(1000);
    }
}
