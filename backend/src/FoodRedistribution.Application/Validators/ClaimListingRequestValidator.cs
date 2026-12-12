using FluentValidation;
using FoodRedistribution.Application.DTOs.Reservations;

namespace FoodRedistribution.Application.Validators;

public class ClaimListingRequestValidator : AbstractValidator<ClaimListingRequest>
{
    public ClaimListingRequestValidator()
    {
        RuleFor(x => x.RequestedServings)
            .GreaterThan(0)
            .WithMessage("Requested servings must be greater than zero.");

        RuleFor(x => x.AssignedVolunteerName)
            .NotEmpty()
            .MaximumLength(150);
    }
}
