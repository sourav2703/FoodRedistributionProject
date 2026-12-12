using FluentValidation;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Listings;

namespace FoodRedistribution.Application.Validators;

public class CreateListingRequestValidator : AbstractValidator<CreateListingRequest>
{
    public static readonly TimeSpan MaximumShelfLife = TimeSpan.FromHours(12);

    public CreateListingRequestValidator(IDateTimeProvider clock)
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

        RuleFor(x => x.HygieneConfirmed)
            .Equal(true)
            .WithMessage("Hygiene confirmation is mandatory before a listing can be published.");

        RuleFor(x => x.PickupAddress)
            .NotEmpty()
            .MaximumLength(500);

        RuleFor(x => x.Latitude)
            .InclusiveBetween(-90d, 90d);

        RuleFor(x => x.Longitude)
            .InclusiveBetween(-180d, 180d);

        RuleFor(x => x.ExpiresAtUtc)
            .GreaterThan(x => x.PreparedAtUtc)
            .WithMessage("Expiry must be after the preparation time.");

        RuleFor(x => x.ExpiresAtUtc)
            .GreaterThan(_ => clock.UtcNow)
            .WithMessage("Expiry must be in the future.");

        RuleFor(x => x)
            .Must(x => x.ExpiresAtUtc - x.PreparedAtUtc <= MaximumShelfLife)
            .WithMessage("Shelf life cannot exceed 12 hours.")
            .WithName("ShelfLife");
    }
}
