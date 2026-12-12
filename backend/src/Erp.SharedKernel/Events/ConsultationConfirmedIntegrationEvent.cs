using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record ConsultationConfirmedIntegrationEvent(
    Guid ConsultationId,
    Guid PatientId,
    Guid? ProviderUserId,
    Guid? TenantId,
    decimal Amount,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
