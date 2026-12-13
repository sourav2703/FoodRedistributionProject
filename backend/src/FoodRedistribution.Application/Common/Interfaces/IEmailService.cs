namespace FoodRedistribution.Application.Common.Interfaces;

/// <summary>Sends transactional email such as the six-digit one-time codes used for login and
/// password reset. Implementations must never return the code to the caller.</summary>
public interface IEmailService
{
    Task SendOtpEmailAsync(
        string toEmail,
        string subject,
        string otpCode,
        string purpose,
        CancellationToken cancellationToken = default);
}
