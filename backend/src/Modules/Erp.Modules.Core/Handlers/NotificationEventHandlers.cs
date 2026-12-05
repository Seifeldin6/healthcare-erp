using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.SharedKernel.Events;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

public sealed class NotificationEventHandlers :
    INotificationHandler<HospitalBookingPaidIntegrationEvent>,
    INotificationHandler<BookingRescheduledIntegrationEvent>,
    INotificationHandler<BookingsSwappedIntegrationEvent>,
    INotificationHandler<HospitalBookingCancelledIntegrationEvent>,
    INotificationHandler<ConsultationConfirmedIntegrationEvent>,
    INotificationHandler<ConsultationCancelledIntegrationEvent>,
    INotificationHandler<PaymentConfirmationFailedIntegrationEvent>,
    INotificationHandler<PaymentRefundedIntegrationEvent>,
    INotificationHandler<SubscriptionStatusChangedIntegrationEvent>
{
    private readonly CoreDbContext _db;
    private readonly NotificationDispatcher _dispatcher;

    public NotificationEventHandlers(CoreDbContext db, NotificationDispatcher dispatcher)
    {
        _db = db;
        _dispatcher = dispatcher;
    }

    public async Task Handle(HospitalBookingPaidIntegrationEvent notification, CancellationToken ct)
    {
        if (!notification.IsConfirmed)
            return;

        var metadata = JsonSerializer.Serialize(new
        {
            bookingId = notification.BookingId,
            tenantId = notification.TenantId,
            amount = notification.Amount,
            currency = notification.Currency
        });

        var patientUserId = await GetPatientUserIdAsync(notification.PatientId, ct);
        if (patientUserId.HasValue)
        {
            await _dispatcher.DispatchAsync(
                patientUserId.Value,
                "BOOKING_CONFIRMED",
                "Hospital Booking Confirmed",
                $"Your hospital booking payment of {notification.Amount:0.00} {notification.Currency} has been confirmed.",
                metadata,
                ct);
        }

        if (notification.DoctorUserId.HasValue && notification.DoctorUserId.Value != Guid.Empty)
        {
            await _dispatcher.DispatchAsync(
                notification.DoctorUserId.Value,
                "BOOKING_CONFIRMED",
                "New Patient Booking Confirmed",
                "A new paid hospital appointment has been scheduled for you.",
                metadata,
                ct);
        }
    }

    public async Task Handle(BookingRescheduledIntegrationEvent notification, CancellationToken ct)
    {
        var patientUserId = await GetPatientUserIdAsync(notification.PatientId, ct);
        if (!patientUserId.HasValue)
            return;

        var metadata = JsonSerializer.Serialize(new
        {
            bookingId = notification.BookingId,
            hospitalCenterId = notification.HospitalCenterId,
            previousStartUtc = notification.PreviousStartUtc,
            newStartUtc = notification.NewStartUtc,
            reason = notification.Reason
        });

        await _dispatcher.DispatchAsync(
            patientUserId.Value,
            "BOOKING_RESCHEDULED",
            "Booking Rescheduled",
            $"Your booking has been rescheduled to {notification.NewStartUtc:yyyy-MM-dd HH:mm} UTC. Reason: {notification.Reason}",
            metadata,
            ct);
    }

    public async Task Handle(BookingsSwappedIntegrationEvent notification, CancellationToken ct)
    {
        var firstUserId = await GetPatientUserIdAsync(notification.FirstPatientId, ct);
        if (firstUserId.HasValue)
        {
            var metadata = JsonSerializer.Serialize(new
            {
                bookingId = notification.FirstBookingId,
                swappedWithBookingId = notification.SecondBookingId,
                hospitalCenterId = notification.HospitalCenterId,
                reason = notification.Reason
            });

            await _dispatcher.DispatchAsync(
                firstUserId.Value,
                "BOOKINGS_SWAPPED",
                "Booking Time Updated",
                $"Your hospital booking slot has been updated. Reason: {notification.Reason}",
                metadata,
                ct);
        }

        var secondUserId = await GetPatientUserIdAsync(notification.SecondPatientId, ct);
        if (secondUserId.HasValue)
        {
            var metadata = JsonSerializer.Serialize(new
            {
                bookingId = notification.SecondBookingId,
                swappedWithBookingId = notification.FirstBookingId,
                hospitalCenterId = notification.HospitalCenterId,
                reason = notification.Reason
            });

            await _dispatcher.DispatchAsync(
                secondUserId.Value,
                "BOOKINGS_SWAPPED",
                "Booking Time Updated",
                $"Your hospital booking slot has been updated. Reason: {notification.Reason}",
                metadata,
                ct);
        }
    }

    public async Task Handle(HospitalBookingCancelledIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            bookingId = notification.BookingId,
            tenantId = notification.TenantId,
            isRefundEligible = notification.IsRefundEligible,
            cancelledByRole = notification.CancelledByRole,
            reason = notification.CancellationReason
        });

        var patientUserId = await GetPatientUserIdAsync(notification.PatientId, ct);
        if (patientUserId.HasValue)
        {
            await _dispatcher.DispatchAsync(
                patientUserId.Value,
                "BOOKING_CANCELLED",
                "Hospital Booking Cancelled",
                $"Your hospital booking was cancelled. Reason: {notification.CancellationReason}",
                metadata,
                ct);
        }

        if (notification.DoctorUserId.HasValue && notification.DoctorUserId.Value != Guid.Empty)
        {
            await _dispatcher.DispatchAsync(
                notification.DoctorUserId.Value,
                "BOOKING_CANCELLED",
                "Patient Booking Cancelled",
                $"A scheduled hospital booking was cancelled ({notification.CancelledByRole}).",
                metadata,
                ct);
        }

        if (notification.IsOnlinePayment && notification.IsRefundEligible && notification.TenantId.HasValue)
        {
            var tenantAdminIds = await GetTenantAdminUserIdsAsync(notification.TenantId.Value, ct);
            await _dispatcher.DispatchManyAsync(
                tenantAdminIds,
                "REFUND_PENDING",
                "Refund Approval Required",
                $"A cancelled online hospital booking requires refund approval. Reason: {notification.CancellationReason}",
                metadata,
                ct);
        }
    }

    public async Task Handle(ConsultationConfirmedIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            consultationId = notification.ConsultationId,
            tenantId = notification.TenantId,
            amount = notification.Amount
        });

        var patientUserId = await GetPatientUserIdAsync(notification.PatientId, ct);
        if (patientUserId.HasValue)
        {
            await _dispatcher.DispatchAsync(
                patientUserId.Value,
                "CONSULTATION_CONFIRMED",
                "Consultation Confirmed",
                "Your consultation payment succeeded and the session is now active.",
                metadata,
                ct);
        }

        if (notification.ProviderUserId.HasValue && notification.ProviderUserId.Value != Guid.Empty)
        {
            await _dispatcher.DispatchAsync(
                notification.ProviderUserId.Value,
                "CONSULTATION_CONFIRMED",
                "New Paid Consultation",
                "A patient has completed payment for your consultation.",
                metadata,
                ct);
        }
    }

    public async Task Handle(ConsultationCancelledIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            consultationId = notification.ConsultationId,
            tenantId = notification.TenantId,
            isRefundEligible = notification.IsRefundEligible,
            cancelledByRole = notification.CancelledByRole,
            reason = notification.CancellationReason
        });

        var patientUserId = await GetPatientUserIdAsync(notification.PatientId, ct);
        if (patientUserId.HasValue)
        {
            await _dispatcher.DispatchAsync(
                patientUserId.Value,
                "CONSULTATION_CANCELLED",
                "Consultation Cancelled",
                $"Your consultation was cancelled. Reason: {notification.CancellationReason}",
                metadata,
                ct);
        }

        if (notification.ConsultantUserId.HasValue && notification.ConsultantUserId.Value != Guid.Empty)
        {
            await _dispatcher.DispatchAsync(
                notification.ConsultantUserId.Value,
                "CONSULTATION_CANCELLED",
                "Consultation Cancelled",
                $"A consultation was cancelled ({notification.CancelledByRole}). Reason: {notification.CancellationReason}",
                metadata,
                ct);

            if (notification.IsRefundEligible)
            {
                var hasRefundablePayment = await _db.Payments
                    .AsNoTracking()
                    .AnyAsync(p => !p.IsDeleted &&
                                   p.ReferenceModule == "Consultations" &&
                                   p.ReferenceEntityId == notification.ConsultationId &&
                                   (p.Status == PaymentStatus.Paid ||
                                    p.Status == PaymentStatus.Completed ||
                                    p.Status == PaymentStatus.RefundPending), ct);

                if (hasRefundablePayment)
                {
                    await _dispatcher.DispatchAsync(
                        notification.ConsultantUserId.Value,
                        "REFUND_PENDING",
                        "Consultation Refund Pending",
                        $"A cancelled consultation requires refund approval. Reason: {notification.CancellationReason}",
                        metadata,
                        ct);
                }
            }
        }
    }

    public async Task Handle(PaymentConfirmationFailedIntegrationEvent notification, CancellationToken ct)
    {
        var payment = await _db.Payments
            .AsNoTracking()
            .Where(p => p.Id == notification.PaymentId ||
                        (p.ReferenceModule == notification.ModuleName &&
                         p.ReferenceEntityId == notification.ReferenceEntityId))
            .Select(p => new { p.Id, p.ReferenceModule, p.ReferenceEntityId, p.TenantId, p.ProviderUserId })
            .FirstOrDefaultAsync(ct);

        if (payment is null)
            return;

        var metadata = JsonSerializer.Serialize(new
        {
            paymentId = payment.Id,
            moduleName = payment.ReferenceModule,
            referenceEntityId = payment.ReferenceEntityId,
            reason = notification.FailureReason
        });

        if (string.Equals(payment.ReferenceModule, "HospitalBookings", StringComparison.OrdinalIgnoreCase) &&
            payment.TenantId.HasValue)
        {
            var tenantAdminIds = await GetTenantAdminUserIdsAsync(payment.TenantId.Value, ct);
            await _dispatcher.DispatchManyAsync(
                tenantAdminIds,
                "PAYMENT_REQUIRES_MANUAL_REVIEW",
                "Payment Requires Manual Review",
                $"An online hospital payment could not be confirmed: {notification.FailureReason}",
                metadata,
                ct);
        }
        else if (string.Equals(payment.ReferenceModule, "Consultations", StringComparison.OrdinalIgnoreCase) &&
                 payment.ProviderUserId.HasValue)
        {
            await _dispatcher.DispatchAsync(
                payment.ProviderUserId.Value,
                "PAYMENT_REQUIRES_MANUAL_REVIEW",
                "Payment Requires Manual Review",
                $"A consultation payment could not be confirmed: {notification.FailureReason}",
                metadata,
                ct);
        }
    }

    public async Task Handle(PaymentRefundedIntegrationEvent notification, CancellationToken ct)
    {
        var payment = await _db.Payments
            .AsNoTracking()
            .Where(p => p.Id == notification.PaymentId)
            .Select(p => new { p.PatientId, p.Amount, p.Currency })
            .FirstOrDefaultAsync(ct);

        if (payment is null)
            return;

        var patientUserId = await GetPatientUserIdAsync(payment.PatientId, ct);
        if (!patientUserId.HasValue)
            return;

        var metadata = JsonSerializer.Serialize(new
        {
            paymentId = notification.PaymentId,
            referenceModule = notification.ReferenceModule,
            referenceEntityId = notification.ReferenceEntityId,
            refundReferenceId = notification.RefundReferenceId,
            refundedAtUtc = notification.RefundedAtUtc
        });

        await _dispatcher.DispatchAsync(
            patientUserId.Value,
            "REFUND_APPROVED",
            "Refund Approved",
            $"Your refund of {payment.Amount:0.00} {payment.Currency} has been approved (Ref: {notification.RefundReferenceId}).",
            metadata,
            ct);
    }

    public async Task Handle(SubscriptionStatusChangedIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            targetType = notification.TargetType,
            targetId = notification.TargetId,
            newStatus = notification.NewStatus,
            expiresAtUtc = notification.ExpiresAtUtc,
            reason = notification.Reason
        });

        await _dispatcher.DispatchAsync(
            notification.RecipientUserId,
            "SUBSCRIPTION_UPDATED",
            "Subscription Status Updated",
            $"Your subscription status is now '{notification.NewStatus}'.{(string.IsNullOrWhiteSpace(notification.Reason) ? string.Empty : $" Reason: {notification.Reason}")}",
            metadata,
            ct);
    }

    private async Task<Guid?> GetPatientUserIdAsync(Guid patientId, CancellationToken ct)
    {
        if (patientId == Guid.Empty)
            return null;

        return await _db.Patients
            .AsNoTracking()
            .Where(p => p.Id == patientId && !p.IsDeleted)
            .Select(p => (Guid?)p.UserId)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<IReadOnlyList<Guid>> GetTenantAdminUserIdsAsync(Guid tenantId, CancellationToken ct)
    {
        return await _db.Users
            .AsNoTracking()
            .Where(u => !u.IsDeleted &&
                        u.IsActive &&
                        u.TenantId == tenantId &&
                        u.Role == UserRole.TenantAdmin)
            .Select(u => u.Id)
            .ToListAsync(ct);
    }
}
