using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

// One external delivery (push, SMS, email or WhatsApp) of an in-app notification. The row is written in the same
// transaction as the notification and sent later by the delivery worker, so a slow provider never delays a request.
public class NotificationDelivery : BaseEntity
{
    public Guid NotificationId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public DeliveryStatus Status { get; private set; } = DeliveryStatus.Queued;
    public int Attempts { get; private set; }
    public DateTimeOffset NextAttemptAtUtc { get; private set; }
    public DateTimeOffset? LockedUntilUtc { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public string? LastErrorCode { get; private set; }

    private NotificationDelivery() { }

    public static NotificationDelivery Queue(Guid notificationId, NotificationChannel channel, DateTimeOffset utcNow)
        => new()
        {
            NotificationId = notificationId,
            Channel = channel,
            NextAttemptAtUtc = utcNow
        };

    public void MarkSent(string? providerMessageId, DateTimeOffset utcNow)
    {
        Status = DeliveryStatus.Sent;
        ProviderMessageId = providerMessageId;
        LastErrorCode = null;
        LockedUntilUtc = null;
        UpdatedAt = utcNow;
    }

    // Back to the queue with a later attempt time.
    public void Retry(string errorCode, DateTimeOffset nextAttemptAtUtc, DateTimeOffset utcNow)
    {
        Status = DeliveryStatus.Queued;
        LastErrorCode = errorCode;
        NextAttemptAtUtc = nextAttemptAtUtc;
        LockedUntilUtc = null;
        UpdatedAt = utcNow;
    }

    public void Fail(string errorCode, DateTimeOffset utcNow)
    {
        Status = DeliveryStatus.Failed;
        LastErrorCode = errorCode;
        LockedUntilUtc = null;
        UpdatedAt = utcNow;
    }

    public void Skip(string reasonCode, DateTimeOffset utcNow)
    {
        Status = DeliveryStatus.Skipped;
        LastErrorCode = reasonCode;
        LockedUntilUtc = null;
        UpdatedAt = utcNow;
    }
}

public class UserPushToken : BaseEntity
{
    public Guid UserId { get; private set; }
    public PushPlatform Platform { get; private set; }
    public string Token { get; private set; } = string.Empty;
    public string? AppVersion { get; private set; }
    public DateTimeOffset LastSeenAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }

    private UserPushToken() { }

    public static UserPushToken Register(Guid userId, PushPlatform platform, string token, string? appVersion, DateTimeOffset utcNow)
        => new()
        {
            UserId = userId,
            Platform = platform,
            Token = token,
            AppVersion = appVersion,
            LastSeenAtUtc = utcNow
        };

    // A token belongs to one device: when another user signs in on it, the token moves to that user.
    public void Reassign(Guid userId, PushPlatform platform, string? appVersion, DateTimeOffset utcNow)
    {
        UserId = userId;
        Platform = platform;
        AppVersion = appVersion;
        LastSeenAtUtc = utcNow;
        RevokedAtUtc = null;
        UpdatedAt = utcNow;
    }

    public void Revoke(DateTimeOffset utcNow)
    {
        RevokedAtUtc ??= utcNow;
        UpdatedAt = utcNow;
    }
}

// Plain table keyed by user, category and channel; a missing row means the default for that channel.
public class NotificationPreference
{
    public Guid UserId { get; set; }
    public string Category { get; set; } = string.Empty;
    public NotificationChannel Channel { get; set; }
    public bool Enabled { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

// Server-side text for out-of-band channels, per notification type, channel and language. Editing creates a new version
// and deactivates the previous one, so earlier wording stays on record. The type "DEFAULT" is the fallback text.
public class NotificationTemplate : BaseEntity
{
    public const string DefaultType = "DEFAULT";

    public string NotificationType { get; private set; } = string.Empty;
    public NotificationChannel Channel { get; private set; }
    public string Locale { get; private set; } = string.Empty;
    public int Version { get; private set; }
    public string? Subject { get; private set; }
    public string Body { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    private NotificationTemplate() { }

    public static NotificationTemplate Create(
        string notificationType,
        NotificationChannel channel,
        string locale,
        int version,
        string? subject,
        string body,
        Guid? updatedByUserId)
        => new()
        {
            NotificationType = notificationType,
            Channel = channel,
            Locale = locale,
            Version = version,
            Subject = subject,
            Body = body,
            IsActive = true,
            UpdatedByUserId = updatedByUserId
        };

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
