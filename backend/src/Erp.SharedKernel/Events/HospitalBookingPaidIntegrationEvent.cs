using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// IsConfirmed false: the charge may have been captured but the booking was not confirmed (the gateway outcome is
// unknown, or the confirmation failed after capture). Core records the payment directly as RequiresManualReview with
// FailureReason. GatewayTransactionId is null only when the charge outcome could not be traced to a gateway intent;
// the gateway idempotency key "hospital-booking-{BookingId}" identifies the charge for reconciliation.
public sealed record HospitalBookingPaidIntegrationEvent(
    Guid BookingId,
    Guid PatientId,
    Guid? TenantId,
    decimal Amount,
    string Currency,
    string? GatewayTransactionId,
    DateTimeOffset PaidAtUtc,
    Guid? PaymentId = null,
    Guid? DoctorUserId = null,
    bool IsConfirmed = true,
    string GatewayProvider = "",
    string? FailureReason = null) : IntegrationEvent;
