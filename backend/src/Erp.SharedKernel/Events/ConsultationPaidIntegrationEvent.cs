using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record ConsultationPaidIntegrationEvent(
    Guid ConsultationId,
    Guid PatientId,
    Guid PaymentId,
    decimal Amount,
    DateTimeOffset PaidAtUtc,
    Guid? ProviderUserId = null,
    Guid? TenantId = null) : IntegrationEvent;
