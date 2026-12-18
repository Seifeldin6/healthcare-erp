namespace Erp.SharedKernel.Interfaces;

// Writes an audit entry at once, in Core's own transaction. Only for reads of protected data and other actions that
// commit nothing in the caller's module; the audit entry of a mutation is staged with DbContext.AddAuditEntry so it
// commits in the same transaction as the change.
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
