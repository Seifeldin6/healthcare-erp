using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Core.Services.Notifications;

// Which provider serves each external channel. Every channel is a real provider or explicitly Disabled; the development
// adapters exist only in Development and tests. A Disabled channel creates no delivery rows.
public sealed class NotificationChannelRegistry
{
    public static readonly IReadOnlyList<NotificationChannel> ExternalChannels =
        [NotificationChannel.Push, NotificationChannel.Email, NotificationChannel.Sms, NotificationChannel.WhatsApp];

    private readonly Dictionary<NotificationChannel, string> _providers;

    public NotificationChannelRegistry(NotificationOptions options, bool isDevelopment)
    {
        _providers = ExternalChannels.ToDictionary(c => c, c => ResolveProvider(c, options.ProviderOf(c), isDevelopment));
    }

    public string ProviderOf(NotificationChannel channel) => _providers.GetValueOrDefault(channel, NotificationProviders.Disabled);

    public bool IsEnabled(NotificationChannel channel) => ProviderOf(channel) != NotificationProviders.Disabled;

    public static string ResolveProvider(NotificationChannel channel, string? configured, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(configured))
            return isDevelopment ? NotificationProviders.Development : NotificationProviders.Disabled;

        var real = RealProviderOf(channel);
        foreach (var candidate in new[] { NotificationProviders.Development, NotificationProviders.Disabled, real })
        {
            if (candidate is null || !string.Equals(candidate, configured.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;

            if (candidate == NotificationProviders.Development && !isDevelopment)
                throw new InvalidOperationException($"Notifications:Channels:{channel}:Provider 'Development' is allowed only in Development. Use a real provider or 'Disabled'.");
            return candidate;
        }

        var allowed = string.Join(", ", new[] { real, NotificationProviders.Development, NotificationProviders.Disabled }.Where(p => p is not null));
        throw new InvalidOperationException($"Notifications:Channels:{channel}:Provider must be one of: {allowed}.");
    }

    // SMS and WhatsApp have no real provider yet (paid services; Product Vision 15.2): they are Disabled outside tests.
    private static string? RealProviderOf(NotificationChannel channel) => channel switch
    {
        NotificationChannel.Push => NotificationProviders.Fcm,
        NotificationChannel.Email => NotificationProviders.Smtp,
        _ => null
    };

    // Startup check shared by the API host: provider names, required settings of the chosen real providers, and one
    // warning per disabled channel.
    public static NotificationChannelRegistry Validate(IConfiguration configuration, bool isDevelopment, ILogger? logger = null)
    {
        var options = NotificationOptions.From(configuration);
        var registry = new NotificationChannelRegistry(options, isDevelopment);

        if (registry.ProviderOf(NotificationChannel.Push) == NotificationProviders.Fcm)
        {
            var fcm = options.Fcm;
            if (string.IsNullOrWhiteSpace(fcm.ProjectId))
                throw new InvalidOperationException("Notifications:Fcm:ProjectId is required when the Push provider is Fcm.");
            if (string.IsNullOrWhiteSpace(fcm.ServiceAccountJson) && string.IsNullOrWhiteSpace(fcm.ServiceAccountJsonPath))
                throw new InvalidOperationException("Notifications:Fcm:ServiceAccountJson or Notifications:Fcm:ServiceAccountJsonPath is required when the Push provider is Fcm.");
        }

        if (registry.ProviderOf(NotificationChannel.Email) == NotificationProviders.Smtp)
        {
            if (string.IsNullOrWhiteSpace(options.Smtp.Host) || string.IsNullOrWhiteSpace(options.Smtp.FromAddress))
                throw new InvalidOperationException("Notifications:Smtp:Host and Notifications:Smtp:FromAddress are required when the Email provider is Smtp.");
        }

        foreach (var channel in ExternalChannels.Where(c => !registry.IsEnabled(c)))
            logger?.LogWarning("Notification channel {Channel} is disabled: no external messages are sent on it.", channel);

        return registry;
    }
}

public static class NotificationChannelRegistration
{
    public static IServiceCollection AddNotificationChannels(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        services.Configure<NotificationOptions>(configuration.GetSection(NotificationOptions.SectionName));
        services.AddSingleton(sp => new NotificationChannelRegistry(NotificationOptions.From(sp.GetRequiredService<IConfiguration>()), isDevelopment));
        services.AddSingleton<DevelopmentDeliveryLog>();
        services.AddSingleton<DisabledChannelSender>();
        services.AddHttpClient<FcmPushNotificationSender>();

        services.AddSingleton<IPushNotificationSender>(sp => sp.GetRequiredService<NotificationChannelRegistry>().ProviderOf(NotificationChannel.Push) switch
        {
            NotificationProviders.Fcm => sp.GetRequiredService<FcmPushNotificationSender>(),
            NotificationProviders.Development => sp.GetRequiredService<DevelopmentSenders>(),
            _ => sp.GetRequiredService<DisabledChannelSender>()
        });
        services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<NotificationChannelRegistry>().ProviderOf(NotificationChannel.Email) switch
        {
            NotificationProviders.Smtp => ActivatorUtilities.CreateInstance<SmtpEmailSender>(sp),
            NotificationProviders.Development => sp.GetRequiredService<DevelopmentSenders>(),
            _ => sp.GetRequiredService<DisabledChannelSender>()
        });
        services.AddSingleton<ISmsSender>(sp => sp.GetRequiredService<NotificationChannelRegistry>().ProviderOf(NotificationChannel.Sms) == NotificationProviders.Development
            ? sp.GetRequiredService<DevelopmentSenders>()
            : sp.GetRequiredService<DisabledChannelSender>());
        services.AddSingleton<IWhatsAppSender>(sp => sp.GetRequiredService<NotificationChannelRegistry>().ProviderOf(NotificationChannel.WhatsApp) == NotificationProviders.Development
            ? sp.GetRequiredService<DevelopmentSenders>()
            : sp.GetRequiredService<DisabledChannelSender>());
        services.AddSingleton<DevelopmentSenders>();
        return services;
    }
}
