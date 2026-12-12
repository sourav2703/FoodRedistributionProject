namespace FoodRedistribution.Domain.Exceptions;

/// <summary>
/// Raised when a row-level concurrency token (e.g. FoodListing.RowVersion) no longer matches.
/// Mapped to HTTP 409 with code LISTING_CONCURRENCY_CONFLICT.
/// </summary>
public class ConcurrencyConflictException : DomainException
{
    public ConcurrencyConflictException(string message)
        : base(message)
    {
        Code = "LISTING_CONCURRENCY_CONFLICT";
    }
}
