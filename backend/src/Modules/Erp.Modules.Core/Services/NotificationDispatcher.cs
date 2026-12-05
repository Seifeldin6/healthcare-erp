using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Hubs;
using Erp.SharedKernel.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Core.Services;

public sealed class NotificationDispatcher
{
    private readonly CoreDbContext _db;
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly IPushNotificationSender _pushSender;
    private readonly ILogger<NotificationDispatcher> _logger;

    public NotificationDispatcher(
        CoreDbContext db,
        IHubContext<NotificationHub> hubContext,
        IPushNotificationSender pushSender,
        ILogger<NotificationDispatcher> logger)
    {
        _db = db;
        _hubContext = hubContext;
        _pushSender = pushSender;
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

        try
        {
            await _pushSender.SendAsync(recipientUserId, type, title, message, metadataJson, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to deliver push notification {NotificationId} ({Type}) to user {UserId}.",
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
