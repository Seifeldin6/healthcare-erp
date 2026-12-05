namespace Erp.SharedKernel.Interfaces;

public interface IAuditLogService
{
    Task LogAsync(
        Guid? actorUserId,
        Guid? tenantId,
        string moduleName,
        string entityName,
        string entityId,
        string actionType,
        string? oldValuesJson = null,
        string? newValuesJson = null,
        string? reason = null,
        CancellationToken ct = default);
}
