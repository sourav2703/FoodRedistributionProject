using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;

namespace FoodRedistribution.Tests.Unit.Auth;

public class JwtTokenServiceTests
{
    private static readonly DateTime Now = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly JwtTokenService _service = CreateService();

    [Fact]
    public void CreateAccessToken_IncludesRequiredClaims()
    {
        var user = CreateUser();

        var token = _service.CreateAccessToken(user);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        jwt.Claims.Should().ContainSingle(c => c.Type == JwtRegisteredClaimNames.Sub && c.Value == user.Id.ToString());
        jwt.Claims.Should().ContainSingle(c => c.Type == JwtRegisteredClaimNames.Email && c.Value == user.Email);
        jwt.Claims.Should().ContainSingle(c => c.Type == "role" && c.Value == "FoodDonor");
        jwt.Claims.Should().ContainSingle(c => c.Type == "verificationStatus" && c.Value == "Approved");
        jwt.Claims.Should().ContainSingle(c => c.Type == "isActive" && c.Value == "true");
        jwt.Claims.Should().ContainSingle(c => c.Type == JwtRegisteredClaimNames.Jti);
        jwt.ValidTo.Should().BeCloseTo(Now.AddMinutes(15), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void RefreshTokens_AreRandomOpaqueAndHashable()
    {
        var first = _service.CreateRefreshToken();
        var second = _service.CreateRefreshToken();

        first.Should().HaveLength(64);
        second.Should().HaveLength(64);
        first.Should().NotBe(second);

        var hash = _service.HashRefreshToken(first);
        hash.Should().HaveLength(64);
        hash.Should().Be(_service.HashRefreshToken(first));
        hash.Should().NotBe(first);
    }

    [Fact]
    public void ExpiryHelpers_UseConfiguredLifetimes()
    {
        _service.GetAccessTokenExpiryUtc().Should().Be(Now.AddMinutes(15));
        _service.GetRefreshTokenExpiryUtc().Should().Be(Now.AddDays(7));
    }

    private static JwtTokenService CreateService()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "unit-test-signing-key-0123456789-abcdefghij",
                ["Jwt:Issuer"] = "FoodRedistribution.Api",
                ["Jwt:Audience"] = "FoodRedistribution.Client",
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Jwt:RefreshTokenDays"] = "7"
            })
            .Build();

        return new JwtTokenService(configuration, new FixedClock(Now));
    }

    private static User CreateUser() => new()
    {
        Id = Guid.NewGuid(),
        FullName = "Donor User",
        Email = "donor@example.test",
        Role = UserRole.FoodDonor,
        VerificationStatus = VerificationStatus.Approved,
        IsActive = true
    };

    private sealed class FixedClock : IDateTimeProvider
    {
        public FixedClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; }
    }
}
