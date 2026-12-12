using FluentValidation;
using FoodRedistribution.Application.DTOs.Reservations;

namespace FoodRedistribution.Application.Validators;

public class VerifyHandoverRequestValidator : AbstractValidator<VerifyHandoverRequest>
{
    public VerifyHandoverRequestValidator()
    {
        RuleFor(x => x.OtpCode)
            .NotEmpty()
            .Length(6)
            .Matches("^[0-9]{6}$")
            .WithMessage("The pickup OTP must be exactly six digits.");

        RuleFor(x => x.QualityRemarks)
            .MaximumLength(1000);

        RuleFor(x => x.QualityRemarks)
            .NotEmpty()
            .When(x => !x.FreshnessVerified)
            .WithMessage("Quality remarks are required when food is rejected as stale.")
            .WithName("QualityRemarks");
    }
}
