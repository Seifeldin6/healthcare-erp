using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Services;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;

namespace Erp.Modules.Core.Handlers;

// Writes the audit entries other modules stage in their outbox with the change they record. The entry keeps the time of
// the change, not the time of delivery, and the inbox makes a redelivery write nothing.
public sealed class AuditEntryRecordedHandler : INotificationHandler<AuditEntryRecordedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public AuditEntryRecordedHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(AuditEntryRecordedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(AuditEntryRecordedHandler), _ =>
        {
            _db.AuditLogs.Add(AuditLog.Create(
                notification.ActorUserId,
                notification.TenantId,
                notification.ModuleName,
                notification.EntityName,
                notification.EntityId,
                AuditLogService.ParseAction(notification.ActionType),
                notification.OldValuesJson,
                notification.NewValuesJson,
                notification.Reason,
                notification.OccurredAtUtc));
            return Task.CompletedTask;
        }, ct);
}
