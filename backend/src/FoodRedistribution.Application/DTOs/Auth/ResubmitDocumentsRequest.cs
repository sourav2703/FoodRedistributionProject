using Microsoft.AspNetCore.Http;

namespace FoodRedistribution.Application.DTOs.Auth;

/// <summary>Replacement KYC documents submitted by a Rejected account.</summary>
public class ResubmitDocumentsRequest
{
    public List<IFormFile> Documents { get; set; } = new();
}
