using Erp.SharedKernel.Interfaces;

namespace Erp.Api.Services;

public sealed class NoOpPushNotificationSender : IPushNotificationSender
{
    public Task SendAsync(
        Guid recipientUserId,
        string type,
        string title,
        string message,
        string? metadataJson,
        CancellationToken ct = default)
        => Task.CompletedTask;
}
