using FluentValidation;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Listings;

namespace FoodRedistribution.Application.Validators;

public class UpdateListingRequestValidator : AbstractValidator<UpdateListingRequest>
{
    public UpdateListingRequestValidator(IDateTimeProvider clock)
    {
        RuleFor(x => x.Title)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(x => x.Description)
            .NotEmpty()
            .MaximumLength(2000);

        RuleFor(x => x.FoodCategory)
            .IsInEnum();

        RuleFor(x => x.StorageCondition)
            .IsInEnum();

        RuleFor(x => x.TotalServings)
            .GreaterThan(0)
            .WithMessage("Total servings must be greater than zero.");

        RuleFor(x => x.PickupAddress)
            .NotEmpty()
            .MaximumLength(500);

        RuleFor(x => x.Latitude)
            .InclusiveBetween(-90d, 90d);

        RuleFor(x => x.Longitude)
            .InclusiveBetween(-180d, 180d);

        RuleFor(x => x.ExpiresAtUtc)
            .GreaterThan(_ => clock.UtcNow)
            .WithMessage("Expiry must be in the future.");
    }
}
