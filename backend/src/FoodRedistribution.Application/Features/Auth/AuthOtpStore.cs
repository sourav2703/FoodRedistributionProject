using System.Security.Cryptography;
using System.Text;
using FoodRedistribution.Application.Common.Interfaces;
using Microsoft.Extensions.Caching.Memory;

namespace FoodRedistribution.Application.Features.Auth;

public enum OtpVerificationResult
{
    Verified,
    Invalid,
    Expired,
    TooManyAttempts
}

/// <summary>
/// In-memory, single-use, five-minute OTP challenges keyed by purpose + normalized email.
/// Codes are stored only as SHA-256 hashes and every challenge allows at most five attempts,
/// so no database migration and no paid SMS/SMTP provider is required for local demos.
/// </summary>
public sealed class AuthOtpStore
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private const string CacheKeyPrefix = "auth-otp:";

    private readonly IMemoryCache _cache;
    private readonly IOtpGenerator _otpGenerator;
    private readonly IDateTimeProvider _clock;
    private readonly object _gate = new();

    public AuthOtpStore(
        IMemoryCache cache,
        IOtpGenerator otpGenerator,
        IDateTimeProvider clock)
    {
        _cache = cache;
        _otpGenerator = otpGenerator;
        _clock = clock;
    }

    /// <returns>The plaintext six-digit code and its absolute expiry.</returns>
    public (string Code, DateTime ExpiresAtUtc) Issue(string purpose, string normalizedEmail)
    {
        var code = _otpGenerator.Generate();
        var expiresAtUtc = _clock.UtcNow.Add(Lifetime);
        var entry = new OtpEntry(Hash(purpose, normalizedEmail, code), expiresAtUtc);

        lock (_gate)
        {
            _cache.Set(Key(purpose, normalizedEmail), entry, new DateTimeOffset(expiresAtUtc));
        }

        return (code, expiresAtUtc);
    }

    public OtpVerificationResult Verify(string purpose, string normalizedEmail, string? providedCode)
    {
        var key = Key(purpose, normalizedEmail);
        var candidate = (providedCode ?? string.Empty).Trim();

        lock (_gate)
        {
            if (!_cache.TryGetValue<OtpEntry>(key, out var entry) || entry is null)
            {
                return OtpVerificationResult.Expired;
            }

            if (entry.ExpiresAtUtc <= _clock.UtcNow)
            {
                _cache.Remove(key);
                return OtpVerificationResult.Expired;
            }

            if (!Matches(entry.Hash, Hash(purpose, normalizedEmail, candidate)))
            {
                entry.Attempts++;
                if (entry.Attempts >= MaxAttempts)
                {
                    _cache.Remove(key);
                    return OtpVerificationResult.TooManyAttempts;
                }

                _cache.Set(key, entry, new DateTimeOffset(entry.ExpiresAtUtc));
                return OtpVerificationResult.Invalid;
            }

            // Single use: a verified code can never be replayed.
            _cache.Remove(key);
            return OtpVerificationResult.Verified;
        }
    }

    private static string Key(string purpose, string normalizedEmail) =>
        $"{CacheKeyPrefix}{purpose}:{normalizedEmail}";

    private static string Hash(string purpose, string normalizedEmail, string code)
    {
        var payload = Encoding.UTF8.GetBytes($"{purpose}|{normalizedEmail}|{code}");
        return Convert.ToHexString(SHA256.HashData(payload));
    }

    private static bool Matches(string expectedHash, string actualHash)
    {
        var expected = Encoding.UTF8.GetBytes(expectedHash);
        var actual = Encoding.UTF8.GetBytes(actualHash);

        return expected.Length == actual.Length
               && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private sealed class OtpEntry
    {
        public OtpEntry(string hash, DateTime expiresAtUtc)
        {
            Hash = hash;
            ExpiresAtUtc = expiresAtUtc;
        }

        public string Hash { get; }
        public DateTime ExpiresAtUtc { get; }
        public int Attempts { get; set; }
    }
}
