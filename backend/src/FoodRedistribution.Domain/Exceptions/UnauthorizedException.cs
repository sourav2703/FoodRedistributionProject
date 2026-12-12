namespace FoodRedistribution.Domain.Exceptions;

/// <summary>Maps to HTTP 401. Used for invalid credentials or refresh tokens.</summary>
public class UnauthorizedException : Exception
{
    public UnauthorizedException(string message) : base(message)
    {
    }

    /// <summary>Optional machine-readable ProblemDetails code, e.g. INVALID_CREDENTIALS.</summary>
    public string? Code { get; init; }
}
