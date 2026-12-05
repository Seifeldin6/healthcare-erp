using MediatR;

namespace Erp.SharedKernel.Events;

public sealed record BookingsSwappedIntegrationEvent(
    Guid FirstBookingId,
    Guid FirstPatientId,
    Guid SecondBookingId,
    Guid SecondPatientId,
    Guid HospitalCenterId,
    string Reason,
    DateTimeOffset OccurredAtUtc) : INotification;
