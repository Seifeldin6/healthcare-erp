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
    DateTimeOffset OccurredAtUtc) : INotification;
