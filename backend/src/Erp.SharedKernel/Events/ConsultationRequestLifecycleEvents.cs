using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// Request lifecycle before payment; Core turns them into notifications. They carry no clinical text.
public sealed record ConsultationRequestedIntegrationEvent(
    Guid ConsultationId,
    Guid PatientId,
    Guid ConsultantUserId,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;

// FeeChanged: the consultant set a fee different from the requested one, so the patient must approve it before paying.
public sealed record ConsultationAcceptedIntegrationEvent(
    Guid ConsultationId,
    Guid PatientId,
    Guid ConsultantUserId,
    decimal AgreedFeeAmount,
    bool FeeChanged,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;

public sealed record ConsultationRejectedIntegrationEvent(
    Guid ConsultationId,
    Guid PatientId,
    Guid ConsultantUserId,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
