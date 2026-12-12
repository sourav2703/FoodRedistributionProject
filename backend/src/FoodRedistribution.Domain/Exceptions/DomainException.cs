namespace FoodRedistribution.Domain.Exceptions;

/// <summary>
/// Base class for expected business-rule violations. Mapped to HTTP 400 unless a
/// more specific subtype is handled first by the global exception middleware.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string message) : base(message)
    {
    }

    public DomainException(string message, Exception innerException) : base(message, innerException)
    {
    }

    /// <summary>Optional machine-readable ProblemDetails code, e.g. LISTING_EXPIRED.</summary>
    public string? Code { get; init; }
}
