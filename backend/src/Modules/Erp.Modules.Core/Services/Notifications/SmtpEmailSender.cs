using System.Net;
using System.Net.Mail;
using System.Text;
using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Notifications;

// Plain-text email through any SMTP server (Mailpit in the development compose). Needs no paid service.
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly SmtpOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<NotificationOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value.Smtp;
        _logger = logger;
    }

    public async Task<DeliveryResult> SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        MailAddress to;
        try
        {
            to = new MailAddress(message.ToAddress);
        }
        catch (FormatException)
        {
            return DeliveryResult.Invalid("EMAIL_ADDRESS_INVALID");
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(_options.FromAddress!, _options.FromName),
            Subject = message.Subject,
            Body = message.Body,
            IsBodyHtml = false,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8
        };
        mail.To.Add(to);

        using var client = new SmtpClient(_options.Host!, _options.Port)
        {
            EnableSsl = _options.UseSsl,
            Timeout = Math.Max(1, _options.TimeoutSeconds) * 1000
        };
        if (!string.IsNullOrWhiteSpace(_options.Username))
            client.Credentials = new NetworkCredential(_options.Username, _options.Password);

        try
        {
            await client.SendMailAsync(mail, ct);
            return DeliveryResult.Sent();
        }
        catch (SmtpFailedRecipientException)
        {
            return DeliveryResult.Invalid("EMAIL_RECIPIENT_REFUSED");
        }
        catch (SmtpException ex)
        {
            _logger.LogWarning("SMTP send failed with status {Status}.", ex.StatusCode);
            return DeliveryResult.Failed("SMTP_ERROR", retryable: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "SMTP send failed.");
            return DeliveryResult.Failed("SMTP_UNAVAILABLE", retryable: true);
        }
    }
}
