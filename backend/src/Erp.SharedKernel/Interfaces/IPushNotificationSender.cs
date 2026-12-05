namespace Erp.SharedKernel.Interfaces;

public interface IPushNotificationSender
{
    Task SendAsync(
        Guid recipientUserId,
        string type,
        string title,
        string message,
        string? metadataJson,
        CancellationToken ct = default);
}
