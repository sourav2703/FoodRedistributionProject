namespace FoodRedistribution.Application.Common.Models;

/// <summary>A private KYC document opened for an authorized admin preview.</summary>
public sealed record KycDocumentStream(
    Stream Content,
    string ContentType,
    string OriginalFileName);
