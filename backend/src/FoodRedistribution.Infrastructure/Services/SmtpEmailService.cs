using System.Net;
using System.Net.Mail;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FoodRedistribution.Infrastructure.Services;

/// <summary>
/// Free Gmail SMTP delivery for one-time codes. Configuration lives under <c>Smtp</c>
/// (Host, Port, EnableSsl, Username, Password, FromEmail, FromName). When the Gmail
/// credentials are missing the request fails with a clear, non-secret message so the admin
/// knows to configure appsettings.Development.json or user secrets.
/// </summary>
public sealed class SmtpEmailService : IEmailService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<SmtpEmailService> _logger;

    public SmtpEmailService(IConfiguration configuration, ILogger<SmtpEmailService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task SendOtpEmailAsync(
        string toEmail,
        string subject,
        string otpCode,
        string purpose,
        CancellationToken cancellationToken = default)
    {
        var host = _configuration["Smtp:Host"] ?? "smtp.gmail.com";
        var port = _configuration.GetValue("Smtp:Port", 587);
        var enableSsl = _configuration.GetValue("Smtp:EnableSsl", true);
        var username = _configuration["Smtp:Username"]?.Trim();
        var password = _configuration["Smtp:Password"];
        var fromEmail = _configuration["Smtp:FromEmail"]?.Trim();
        var fromName = _configuration["Smtp:FromName"] ?? "Food Rescue India";

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            throw new DomainException(
                "Email OTP delivery is not configured. Set Smtp:Username and Smtp:Password " +
                "(Gmail app password) in appsettings.Development.json or user secrets.")
            {
                Code = "EMAIL_NOT_CONFIGURED"
            };
        }

        if (string.IsNullOrWhiteSpace(fromEmail))
        {
            fromEmail = username;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(fromEmail, fromName),
            Subject = subject,
            SubjectEncoding = System.Text.Encoding.UTF8,
            Body = BuildHtmlBody(otpCode, purpose),
            BodyEncoding = System.Text.Encoding.UTF8,
            IsBodyHtml = true
        };
        message.To.Add(toEmail);

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(username, password)
        };

        await client.SendMailAsync(message, cancellationToken);
        _logger.LogInformation("OTP email ({Purpose}) sent to {Email}.", purpose, toEmail);
    }

    private static string BuildHtmlBody(string otpCode, string purpose)
    {
        var heading = purpose == "password-reset"
            ? "Reset your Food Rescue India password"
            : "Sign in to Food Rescue India";

        return $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;background:#f8fafc;padding:28px">
              <div style="max-width:520px;margin:0 auto;background:#ffffff;border:1px solid #e2e8f0;border-radius:14px;overflow:hidden">
                <div style="background:#059669;color:#ffffff;padding:20px 26px;font-size:19px;font-weight:700">
                  Food Rescue India
                </div>
                <div style="padding:26px">
                  <h2 style="margin:0 0 10px;color:#0f172a;font-size:20px">{heading}</h2>
                  <p style="margin:0 0 18px;color:#475569;font-size:14px;line-height:1.6">
                    Use the one-time code below. It expires in five minutes and can only be used once.
                  </p>
                  <div style="letter-spacing:8px;font-size:32px;font-weight:700;color:#047857;
                              background:#ecfdf5;border:1px dashed #6ee7b7;border-radius:12px;
                              padding:16px;text-align:center">{otpCode}</div>
                  <p style="margin:20px 0 0;color:#64748b;font-size:12px;line-height:1.6">
                    If you did not request this code, you can safely ignore this email.
                    Never share this code with anyone.
                  </p>
                </div>
              </div>
            </div>
            """;
    }
}
