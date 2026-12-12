namespace FoodRedistribution.Application.Common.Interfaces;

public interface IOtpGenerator
{
    /// <summary>Returns a cryptographically random 6-digit code, zero-padded on the left.</summary>
    string Generate();
}
