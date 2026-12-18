using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record ConsultationCancelledIntegrationEvent(
    Guid ConsultationId,
    Guid PatientId,
    Guid? PaymentId,
    bool IsRefundEligible,
    string CancelledByRole,
    Guid CancelledByUserId,
    string CancellationReason,
    DateTimeOffset OccurredAtUtc,
    Guid? ConsultantUserId = null,
    Guid? TenantId = null) : IntegrationEvent;
