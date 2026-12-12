namespace FoodRedistribution.Domain.Exceptions;

/// <summary>
/// Raised when a listing is expired or past its ExpiresAtUtc and can no longer be claimed.
/// </summary>
public class ExpiredListingException : DomainException
{
    public ExpiredListingException(Guid listingId)
        : base($"Listing '{listingId}' has expired and can no longer be claimed.")
    {
        Code = "LISTING_EXPIRED";
    }
}
