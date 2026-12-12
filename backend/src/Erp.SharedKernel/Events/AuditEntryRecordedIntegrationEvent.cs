using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// An audit entry staged in the outbox of the module that made the change, so it commits in the same transaction as the
// change it records; Core writes it to the audit log.
public sealed record AuditEntryRecordedIntegrationEvent(
    Guid? ActorUserId,
    Guid? TenantId,
    string ModuleName,
    string EntityName,
    string EntityId,
    string ActionType,
    string? OldValuesJson,
    string? NewValuesJson,
    string? Reason,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
