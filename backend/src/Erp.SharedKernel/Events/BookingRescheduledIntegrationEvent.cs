using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record BookingRescheduledIntegrationEvent(
    Guid BookingId,
    Guid PatientId,
    Guid HospitalCenterId,
    DateTimeOffset PreviousStartUtc,
    DateTimeOffset NewStartUtc,
    string Reason,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
