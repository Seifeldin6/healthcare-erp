using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Hubs;
using Erp.Modules.Core.Services.Notifications;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Core.Services;

// Writes the in-app notification and, in the same transaction, one queued delivery per external channel the type allows,
// the user enabled and a provider serves. The in-app SignalR push goes out right after the commit; the delivery worker
// sends everything else, so a slow provider never delays the request or the in-app notification.
public sealed class NotificationDispatcher
{
    private readonly CoreDbContext _db;
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly NotificationChannelRegistry _channels;
    private readonly ILogger<NotificationDispatcher> _logger;

    public NotificationDispatcher(
        CoreDbContext db,
        IHubContext<NotificationHub> hubContext,
        NotificationChannelRegistry channels,
        ILogger<NotificationDispatcher> logger)
    {
        _db = db;
        _hubContext = hubContext;
        _channels = channels;
        _logger = logger;
    }

    public async Task DispatchAsync(
        Guid recipientUserId,
        string type,
        string title,
        string message,
        string? metadataJson = null,
        CancellationToken ct = default)
    {
        if (recipientUserId == Guid.Empty)
            return;

        var notification = Notification.Create(recipientUserId, type, title, message, metadataJson);
        _db.Notifications.Add(notification);

        var info = NotificationTypeCatalog.Resolve(type);
        var candidates = NotificationTypeCatalog.AllowedExternalChannels(info).Where(_channels.IsEnabled).ToList();
        if (candidates.Count > 0)
        {
            var preferences = await _db.NotificationPreferences.AsNoTracking()
                .Where(p => p.UserId == recipientUserId && p.Category == info.Category)
                .ToListAsync(ct);

            var now = DateTimeOffset.UtcNow;
            foreach (var channel in NotificationPreferencePolicy.ChannelsFor(info, preferences).Where(candidates.Contains))
                _db.NotificationDeliveries.Add(NotificationDelivery.Queue(notification.Id, channel, now));
        }

        await _db.SaveChangesAsync(ct);

        var dto = new NotificationEndpoints.NotificationResponse(
            notification.Id,
            notification.RecipientUserId,
            notification.Type,
            notification.Title,
            notification.Message,
            notification.MetadataJson,
            notification.IsRead,
            notification.ReadAtUtc,
            notification.CreatedAtUtc);

        try
        {
            await _hubContext.Clients
                .Group(NotificationHub.GetUserGroup(recipientUserId))
                .SendAsync("ReceiveNotification", dto, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to deliver SignalR notification {NotificationId} ({Type}) to user {UserId}.",
                notification.Id,
                type,
                recipientUserId);
        }
    }

    public async Task DispatchManyAsync(
        IEnumerable<Guid> recipientUserIds,
        string type,
        string title,
        string message,
        string? metadataJson = null,
        CancellationToken ct = default)
    {
        foreach (var userId in recipientUserIds.Where(id => id != Guid.Empty).Distinct())
        {
            await DispatchAsync(userId, type, title, message, metadataJson, ct);
        }
    }
}
