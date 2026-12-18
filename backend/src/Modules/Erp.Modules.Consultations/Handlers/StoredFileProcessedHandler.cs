using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Hubs;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Consultations.Handlers;

// Tells the chat room when the media worker finished an attachment, so clients swap the pending state for the file
// (or the rejection) without polling. Only ids and the state travel; the file stays behind authorized endpoints.
public sealed class StoredFileProcessedHandler : INotificationHandler<StoredFileProcessedIntegrationEvent>
{
    private readonly ConsultationsDbContext _db;
    private readonly IHubContext<ConsultationHub> _hub;
    private readonly ILogger<StoredFileProcessedHandler> _logger;

    public StoredFileProcessedHandler(ConsultationsDbContext db, IHubContext<ConsultationHub> hub, ILogger<StoredFileProcessedHandler> logger)
    {
        _db = db;
        _hub = hub;
        _logger = logger;
    }

    public Task Handle(StoredFileProcessedIntegrationEvent notification, CancellationToken ct)
    {
        if (notification.ScopeType != MediaScopeTypes.Consultation)
            return Task.CompletedTask;

        return _db.HandleOnceAsync(notification, nameof(StoredFileProcessedHandler), async token =>
        {
            var roomId = await _db.ChatRooms.AsNoTracking()
                .Where(r => r.ConsultationId == notification.ScopeId && !r.IsDeleted)
                .Select(r => (Guid?)r.Id)
                .FirstOrDefaultAsync(token);
            if (roomId is null)
                return;

            await AfterCommit.PushAsync(() => _hub.Clients.Group(roomId.Value.ToString()).SendAsync("AttachmentStatusChanged", new
            {
                ConsultationId = notification.ScopeId,
                ChatRoomId = roomId.Value,
                notification.FileId,
                notification.Status,
                notification.RejectionCode,
                notification.ProcessedAtUtc
            }, CancellationToken.None), _logger);
        }, ct);
    }
}
