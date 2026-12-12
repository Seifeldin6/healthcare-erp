namespace Erp.SharedKernel.Interfaces;

public sealed record EmailMessage(string ToAddress, string Subject, string Body);

public interface IEmailSender
{
    Task<DeliveryResult> SendAsync(EmailMessage message, CancellationToken ct = default);
}

public interface ISmsSender
{
    Task<DeliveryResult> SendAsync(string phoneNumber, string text, CancellationToken ct = default);
}

// WhatsApp business messages use pre-approved templates identified by a key, with ordered named parameters.
public interface IWhatsAppSender
{
    Task<DeliveryResult> SendTemplateAsync(
        string phoneNumber,
        string templateKey,
        IReadOnlyDictionary<string, string> parameters,
        CancellationToken ct = default);
}
