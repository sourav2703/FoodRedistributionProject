namespace FoodRedistribution.Domain.Exceptions;

/// <summary>Maps to HTTP 409. Used for duplicate resources such as an already-registered email.</summary>
public class ConflictException : Exception
{
    public ConflictException(string message) : base(message)
    {
    }

    /// <summary>Optional machine-readable ProblemDetails code, e.g. EMAIL_ALREADY_REGISTERED.</summary>
    public string? Code { get; init; }
}
