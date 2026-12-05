using MediatR;

namespace Erp.SharedKernel.Events;

public sealed record HospitalBookingCancelledIntegrationEvent(
    Guid BookingId,
    Guid PatientId,
    Guid? PaymentId,
    bool IsOnlinePayment,
    bool IsRefundEligible,
    string CancelledByRole,
    Guid CancelledByUserId,
    string CancellationReason,
    DateTimeOffset OccurredAtUtc,
    Guid? TenantId = null,
    Guid? DoctorUserId = null) : INotification;
