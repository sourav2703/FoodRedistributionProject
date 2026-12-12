using System.Globalization;
using System.Security.Cryptography;
using FoodRedistribution.Application.Common.Interfaces;

namespace FoodRedistribution.Infrastructure.Services;

/// <summary>
/// Generates an unpredictable six-digit pickup OTP using the platform CSPRNG.
/// </summary>
public sealed class CryptoOtpGenerator : IOtpGenerator
{
    public string Generate() =>
        RandomNumberGenerator.GetInt32(100_000, 1_000_000)
            .ToString(CultureInfo.InvariantCulture);
}
