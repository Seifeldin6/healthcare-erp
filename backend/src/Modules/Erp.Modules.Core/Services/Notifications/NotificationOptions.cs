using Erp.Modules.Core.Enums;
using Microsoft.Extensions.Configuration;

namespace Erp.Modules.Core.Services.Notifications;

public static class NotificationProviders
{
    public const string Fcm = "Fcm";
    public const string Smtp = "Smtp";
    public const string Development = "Development";
    public const string Disabled = "Disabled";
}

public sealed class ChannelOptions
{
    public string? Provider { get; set; }
}

public sealed class FcmOptions
{
    public string? ProjectId { get; set; }

    // The service account key (JSON) inline or as a file path; a secret that comes from the environment, never from a
    // committed file.
    public string? ServiceAccountJson { get; set; }
    public string? ServiceAccountJsonPath { get; set; }
    public string ApiBaseUrl { get; set; } = "https://fcm.googleapis.com";
    public int TimeoutSeconds { get; set; } = 15;
}

public sealed class SmtpOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? FromAddress { get; set; }
    public string FromName { get; set; } = "Healthcare ERP";
    public int TimeoutSeconds { get; set; } = 15;
}

public sealed class ChannelsOptions
{
    public ChannelOptions Push { get; set; } = new();
    public ChannelOptions Email { get; set; } = new();
    public ChannelOptions Sms { get; set; } = new();
    public ChannelOptions WhatsApp { get; set; } = new();
}

public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";

    public bool BackgroundDeliveryEnabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 50;
    public int MaxAttempts { get; set; } = 5;
    public int BaseRetryDelaySeconds { get; set; } = 30;
    public int MaxRetryDelaySeconds { get; set; } = 3600;
    public int LeaseSeconds { get; set; } = 120;
    public int MaxConcurrencyPerChannel { get; set; } = 4;
    public string AppName { get; set; } = "Healthcare ERP";

    // Finished deliveries (sent, failed, skipped) are deleted after this many days; the in-app notification stays.
    public bool DeliveryRetentionEnabled { get; set; } = true;
    public int DeliveryRetentionDays { get; set; } = 90;
    public int DeliveryRetentionBatchSize { get; set; } = 1000;
    public int DeliveryRetentionIntervalMinutes { get; set; } = 60;

    // Web page that receives the signed reminder links (confirmLink, cancelLink): "{base}?action=confirm&token=...". When
    // unset, reminders carry the tokens in the in-app notification only and the email links render empty.
    public string? BookingActionBaseUrl { get; set; }
    public ChannelsOptions Channels { get; set; } = new();
    public FcmOptions Fcm { get; set; } = new();
    public SmtpOptions Smtp { get; set; } = new();

    public static NotificationOptions From(IConfiguration configuration)
        => configuration.GetSection(SectionName).Get<NotificationOptions>() ?? new NotificationOptions();

    public string? ProviderOf(NotificationChannel channel) => channel switch
    {
        NotificationChannel.Push => Channels.Push.Provider,
        NotificationChannel.Email => Channels.Email.Provider,
        NotificationChannel.Sms => Channels.Sms.Provider,
        NotificationChannel.WhatsApp => Channels.WhatsApp.Provider,
        _ => null
    };
}
