using FluentValidation;
using FoodRedistribution.Application.DTOs.Auth;

namespace FoodRedistribution.Application.Validators;

public class ResubmitDocumentsRequestValidator : AbstractValidator<ResubmitDocumentsRequest>
{
    public ResubmitDocumentsRequestValidator()
    {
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
