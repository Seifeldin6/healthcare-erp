using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;

namespace Erp.Modules.Core.Services.Notifications;

public static class NotificationPreferencePolicy
{
    // External channels one notification may use for this user: allowed for the type, enabled by the user (or by the
    // default), and not switched off for a mandatory category.
    public static IReadOnlyList<NotificationChannel> ChannelsFor(NotificationTypeInfo info, IReadOnlyCollection<NotificationPreference> preferences)
        => NotificationTypeCatalog.AllowedExternalChannels(info)
            .Where(channel => IsEnabled(info, channel, preferences))
            .ToList();

    public static bool IsEnabled(NotificationTypeInfo info, NotificationChannel channel, IReadOnlyCollection<NotificationPreference> preferences)
    {
        var stored = preferences.FirstOrDefault(p => p.Category == info.Category && p.Channel == channel);
        if (info.Mandatory)
            return NotificationTypeCatalog.DefaultEnabled(channel) || stored?.Enabled == true;

        return stored?.Enabled ?? NotificationTypeCatalog.DefaultEnabled(channel);
    }
}
