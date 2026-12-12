using FluentAssertions;
using FoodRedistribution.Infrastructure.Services;

namespace FoodRedistribution.Tests.Unit.Listings;

public class CryptoOtpGeneratorTests
{
    [Fact]
    public void Generate_AlwaysReturnsSixNumericDigits()
    {
        var generator = new CryptoOtpGenerator();

        for (var i = 0; i < 250; i++)
        {
            var code = generator.Generate();

            code.Should().MatchRegex("^[0-9]{6}$");
            int.Parse(code).Should().BeInRange(100_000, 999_999);
        }
    }

    [Fact]
    public void Generate_IsNotConstant()
    {
        var generator = new CryptoOtpGenerator();
        var codes = Enumerable.Range(0, 20).Select(_ => generator.Generate()).Distinct().Count();

        codes.Should().BeGreaterThan(1);
    }
}
