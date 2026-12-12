namespace FoodRedistribution.Application.DTOs.Reservations;

/// <summary>Payload for <c>POST /api/reservations/{id}/verify-handover</c>.</summary>
public sealed class VerifyHandoverRequest
{
    public string OtpCode { get; set; } = string.Empty;

    public bool FreshnessVerified { get; set; }

    public string? QualityRemarks { get; set; }
}
