using MediatR;

namespace Erp.SharedKernel.Events;

public sealed record HospitalBookingPaidIntegrationEvent(
    Guid BookingId,
    Guid PatientId,
    Guid? TenantId,
    decimal Amount,
    string Currency,
    string GatewayTransactionId,
    DateTimeOffset PaidAtUtc,
    Guid? PaymentId = null) : INotification;
