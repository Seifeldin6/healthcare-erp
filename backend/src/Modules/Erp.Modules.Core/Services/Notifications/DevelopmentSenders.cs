using System.Collections.Concurrent;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Core.Services.Notifications;

public sealed record DevelopmentDelivery(
    NotificationChannel Channel,
    string Target,
    string? Subject,
    string Text,
    string? NotificationType,
    Guid? NotificationId,
    DateTimeOffset SentAtUtc);

// In-memory record of what the development adapters "sent", so tests and developers can inspect it. Bounded; never
// persisted and only filled in Development and tests.
public sealed class DevelopmentDeliveryLog
{
    private const int Capacity = 500;
    private readonly ConcurrentQueue<DevelopmentDelivery> _items = new();

    public IReadOnlyList<DevelopmentDelivery> Snapshot() => _items.ToArray();

    internal void Add(DevelopmentDelivery delivery)
    {
        _items.Enqueue(delivery);
        while (_items.Count > Capacity && _items.TryDequeue(out _))
        {
        }
    }
}

// Development and test adapter for every channel: records the message in memory and logs only the channel.
public sealed class DevelopmentSenders : IPushNotificationSender, IEmailSender, ISmsSender, IWhatsAppSender
{
    private readonly DevelopmentDeliveryLog _log;
    private readonly ILogger<DevelopmentSenders> _logger;

    public DevelopmentSenders(DevelopmentDeliveryLog log, ILogger<DevelopmentSenders> logger)
    {
        _log = log;
        _logger = logger;
    }

    public Task<DeliveryResult> SendAsync(PushTarget target, string title, string type, Guid notificationId, CancellationToken ct = default)
        => Record(NotificationChannel.Push, target.Token, null, title, type, notificationId);

    public Task<DeliveryResult> SendAsync(EmailMessage message, CancellationToken ct = default)
        => Record(NotificationChannel.Email, message.ToAddress, message.Subject, message.Body, null, null);

    public Task<DeliveryResult> SendAsync(string phoneNumber, string text, CancellationToken ct = default)
        => Record(NotificationChannel.Sms, phoneNumber, null, text, null, null);

    public Task<DeliveryResult> SendTemplateAsync(string phoneNumber, string templateKey, IReadOnlyDictionary<string, string> parameters, CancellationToken ct = default)
        => Record(NotificationChannel.WhatsApp, phoneNumber, templateKey, string.Join(", ", parameters.Select(p => $"{p.Key}={p.Value}")), null, null);

    private Task<DeliveryResult> Record(NotificationChannel channel, string target, string? subject, string text, string? type, Guid? notificationId)
    {
        _log.Add(new DevelopmentDelivery(channel, target, subject, text, type, notificationId, DateTimeOffset.UtcNow));
        _logger.LogInformation("Development adapter accepted a {Channel} message.", channel);
        return Task.FromResult(DeliveryResult.Sent($"dev-{Guid.NewGuid():N}"));
    }
}

// Registered for a channel whose provider is Disabled; the worker never calls it because no rows are queued.
public sealed class DisabledChannelSender : IPushNotificationSender, IEmailSender, ISmsSender, IWhatsAppSender
{
    private static readonly Task<DeliveryResult> Result = Task.FromResult(DeliveryResult.Failed("CHANNEL_DISABLED", retryable: false));

    public Task<DeliveryResult> SendAsync(PushTarget target, string title, string type, Guid notificationId, CancellationToken ct = default) => Result;

    public Task<DeliveryResult> SendAsync(EmailMessage message, CancellationToken ct = default) => Result;

    public Task<DeliveryResult> SendAsync(string phoneNumber, string text, CancellationToken ct = default) => Result;

    public Task<DeliveryResult> SendTemplateAsync(string phoneNumber, string templateKey, IReadOnlyDictionary<string, string> parameters, CancellationToken ct = default) => Result;
}
