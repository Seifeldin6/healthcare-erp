using Erp.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;

namespace Erp.SharedKernel.Messaging;

public static class AuditOutboxExtensions
{
    // The audit entry of a mutation: staged before SaveChanges, it commits or rolls back with the change it records, so a
    // committed change never lacks its audit row. Reads of clinical data, which change nothing, use IAuditLogService.
    public static void AddAuditEntry(
        this DbContext db,
        Guid? actorUserId,
        Guid? tenantId,
        string moduleName,
        string entityName,
        string entityId,
        string actionType,
        string? oldValuesJson = null,
        string? newValuesJson = null,
        string? reason = null)
        => db.AddIntegrationEvent(new AuditEntryRecordedIntegrationEvent(
            actorUserId,
            tenantId,
            moduleName,
            entityName,
            entityId,
            actionType,
            oldValuesJson,
            newValuesJson,
            reason,
            DateTimeOffset.UtcNow));
}
