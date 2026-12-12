using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record ConsultationExpiredIntegrationEvent(
    Guid ConsultationId,
    Guid PatientId,
    Guid? ConsultantUserId,
    string Reason,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
