namespace Erp.SharedKernel.Interfaces;

// Outcome of one external delivery attempt. Only a code is kept, never a provider message or recipient detail.
public sealed record DeliveryResult(
    bool Success,
    string? ProviderMessageId = null,
    string? ErrorCode = null,
    bool Retryable = false,
    bool InvalidTarget = false)
{
    public static DeliveryResult Sent(string? providerMessageId = null) => new(true, providerMessageId);

    public static DeliveryResult Failed(string errorCode, bool retryable) => new(false, null, errorCode, retryable);

    // The recipient address or token is permanently unusable; retrying cannot help.
    public static DeliveryResult Invalid(string errorCode) => new(false, null, errorCode, false, true);
}

public sealed record PushTarget(string Platform, string Token);

// Push goes through a provider outside Egypt, so it carries only a generic title plus the notification type and id; the
// app reads the details over the API.
public interface IPushNotificationSender
{
    Task<DeliveryResult> SendAsync(PushTarget target, string title, string type, Guid notificationId, CancellationToken ct = default);
}
