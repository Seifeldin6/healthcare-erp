using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record HospitalBookingNoShowIntegrationEvent(
    Guid BookingId,
    Guid PatientId,
    Guid TenantId,
    DateTimeOffset ScheduledStartUtc,
    Guid MarkedByUserId,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
