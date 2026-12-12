using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

public class AuditLog : BaseEntity
{
    public Guid? UserId { get; private set; }
    public Guid? TenantId { get; private set; }
    public string ModuleName { get; private set; } = string.Empty;
    public string EntityName { get; private set; } = string.Empty;
    public string EntityId { get; private set; } = string.Empty;
    public AuditActionType ActionType { get; private set; }
    public string? Reason { get; private set; }
    public string? OldValuesJson { get; private set; }
    public string? NewValuesJson { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private AuditLog() { }

    public static AuditLog Create(
        Guid? userId,
        Guid? tenantId,
        string moduleName,
        string entityName,
        string entityId,
        AuditActionType actionType,
        string? oldValuesJson,
        string? newValuesJson,
        string? reason = null,
        DateTimeOffset? occurredAtUtc = null)
    {
        return new AuditLog
        {
            OccurredAtUtc = occurredAtUtc ?? DateTimeOffset.UtcNow,
            UserId = userId,
            TenantId = tenantId,
            ModuleName = moduleName,
            EntityName = entityName,
            EntityId = entityId,
            ActionType = actionType,
            Reason = reason,
            OldValuesJson = oldValuesJson,
            NewValuesJson = newValuesJson
        };
    }
}
