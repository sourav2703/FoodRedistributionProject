using FoodRedistribution.Application.Common.Interfaces;

namespace FoodRedistribution.Infrastructure.Identity;

/// <summary>BCrypt password hashing with the dissertation-mandated work factor of 12.</summary>
public class BcryptPasswordHasher : IPasswordHasher
{
    public const int WorkFactor = 12;

    public string Hash(string password) =>
        BCrypt.Net.BCrypt.HashPassword(password, workFactor: WorkFactor);

    public bool Verify(string password, string passwordHash) =>
        BCrypt.Net.BCrypt.Verify(password, passwordHash);
}
