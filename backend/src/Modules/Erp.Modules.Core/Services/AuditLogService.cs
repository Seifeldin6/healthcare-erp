using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;

namespace Erp.Modules.Core.Services;

public sealed class AuditLogService : IAuditLogService
{
    private readonly CoreDbContext _db;

    public AuditLogService(CoreDbContext db)
    {
        _db = db;
    }

    public async Task LogAsync(
        Guid? actorUserId,
        Guid? tenantId,
        string moduleName,
        string entityName,
        string entityId,
        string actionType,
        string? oldValuesJson = null,
        string? newValuesJson = null,
        string? reason = null,
        CancellationToken ct = default)
    {
        var entry = AuditLog.Create(
            actorUserId,
            tenantId,
            moduleName,
            entityName,
            entityId,
            ParseAction(actionType),
            oldValuesJson,
            newValuesJson,
            reason);

        _db.AuditLogs.Add(entry);
        await _db.SaveChangesAsync(ct);
    }

    internal static AuditActionType ParseAction(string actionType)
        => Enum.TryParse<AuditActionType>(actionType, true, out var action) ? action : AuditActionType.Update;
}
