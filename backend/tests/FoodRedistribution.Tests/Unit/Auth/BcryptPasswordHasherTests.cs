using FluentAssertions;
using FoodRedistribution.Infrastructure.Identity;

namespace FoodRedistribution.Tests.Unit.Auth;

public class BcryptPasswordHasherTests
{
    private readonly BcryptPasswordHasher _hasher = new();

    [Fact]
    public void Hash_ProducesVerifiableHash()
    {
        const string password = "Str0ngPass";

        var hash = _hasher.Hash(password);

        hash.Should().NotBe(password);
        hash.Should().StartWith("$2");
        _hasher.Verify(password, hash).Should().BeTrue();
    }

    [Fact]
    public void Verify_WrongPassword_ReturnsFalse()
    {
        var hash = _hasher.Hash("Str0ngPass");

        _hasher.Verify("WrongPass1", hash).Should().BeFalse();
    }

    [Fact]
    public void Hash_IsSalted_SoSamePasswordProducesDifferentHashes()
    {
        const string password = "Str0ngPass";

        var first = _hasher.Hash(password);
        var second = _hasher.Hash(password);

        first.Should().NotBe(second);
        _hasher.Verify(password, first).Should().BeTrue();
        _hasher.Verify(password, second).Should().BeTrue();
    }
}
