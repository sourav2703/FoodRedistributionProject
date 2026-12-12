using FluentValidation;
using FoodRedistribution.Application.DTOs.Auth;
using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.Validators;

public class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Full name is required.")
            .MaximumLength(150);

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("A valid email address is required.")
            .MaximumLength(256);

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters.")
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.");

        RuleFor(x => x.PhoneNumber)
            .NotEmpty().WithMessage("Phone number is required.")
            .MaximumLength(20);

        RuleFor(x => x.Role)
            .Must(role => role is UserRole.FoodDonor or UserRole.VerifiedNGO)
            .WithMessage("Only FoodDonor and VerifiedNGO accounts may self-register.");

        When(x => x.Role == UserRole.FoodDonor, () =>
        {
            RuleFor(x => x.FssaiLicenseNumber)
                .NotEmpty().WithMessage("Food donors must supply an FSSAI license number.")
                .MaximumLength(50);

            RuleFor(x => x.TradeOrGstNumber).MaximumLength(50);
        });

        When(x => x.Role == UserRole.VerifiedNGO, () =>
        {
            RuleFor(x => x.NgoRegistrationNumber)
                .NotEmpty().WithMessage("NGOs must supply a registration number.")
                .MaximumLength(50);

            RuleFor(x => x.DistributingAgencyName)
                .NotEmpty().WithMessage("NGOs must supply a distributing agency name.")
                .MaximumLength(200);

            RuleFor(x => x.MaxServingCapacity)
                .NotNull().WithMessage("NGOs must supply a maximum serving capacity.")
                .GreaterThan(0).WithMessage("Maximum serving capacity must be greater than zero.");
        });

        RuleFor(x => x.Latitude)
            .InclusiveBetween(-90d, 90d)
            .When(x => x.Latitude.HasValue);

        RuleFor(x => x.Longitude)
            .InclusiveBetween(-180d, 180d)
            .When(x => x.Longitude.HasValue);

        RuleFor(x => x.Documents)
            .NotNull().WithMessage("KYC documents are required.")
            .Must(docs => docs.Count is >= KycFileRules.MinDocumentCount and <= KycFileRules.MaxDocumentCount)
            .WithMessage("Upload between 1 and 3 KYC documents.");

        RuleForEach(x => x.Documents)
            .Must(KycFileRules.HasAllowedExtension)
            .WithMessage("Only .pdf, .jpg, .jpeg, and .png files are allowed.");

        RuleForEach(x => x.Documents)
            .Must(KycFileRules.HasAllowedSize)
            .WithMessage("Each KYC document must be between 1 byte and 5 MB.");
    }
}
