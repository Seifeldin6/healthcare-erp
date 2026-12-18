using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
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
    INotificationHandler<ConsultantStatusChangedIntegrationEvent>,
    INotificationHandler<HospitalBookingNoShowIntegrationEvent>,
    INotificationHandler<ConsultationExpiredIntegrationEvent>,
    INotificationHandler<ConsultationRequestedIntegrationEvent>,
    INotificationHandler<ConsultationAcceptedIntegrationEvent>,
    INotificationHandler<ConsultationRejectedIntegrationEvent>,
    INotificationHandler<TenantModulesChangedIntegrationEvent>,
    INotificationHandler<SubscriptionRenewalDueIntegrationEvent>
{
    private readonly CoreDbContext _db;
    private readonly NotificationDispatcher _dispatcher;
    private readonly PatientNotificationFanOut _patients;

    public NotificationEventHandlers(CoreDbContext db, NotificationDispatcher dispatcher, PatientNotificationFanOut patients)
    {
        _db = db;
        _dispatcher = dispatcher;
        _patients = patients;
    }

    public Task Handle(HospitalBookingPaidIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleHospitalBookingPaidIntegrationEventAsync(notification, token), ct);

    private async Task HandleHospitalBookingPaidIntegrationEventAsync(HospitalBookingPaidIntegrationEvent notification, CancellationToken ct)
    {
        if (!notification.IsConfirmed)
        {
            if (notification.TenantId.HasValue)
            {
                var tenantAdminIds = await GetTenantAdminUserIdsAsync(notification.TenantId.Value, ct);
                await _dispatcher.DispatchManyAsync(
                    tenantAdminIds,
                    "PAYMENT_REQUIRES_MANUAL_REVIEW",
                    "Payment Requires Manual Review",
                    "An online hospital booking payment could not be confirmed and needs review.",
                    JsonSerializer.Serialize(new { bookingId = notification.BookingId, paymentId = notification.PaymentId, tenantId = notification.TenantId }),
                    ct);
            }

            return;
        }

        var metadata = JsonSerializer.Serialize(new
        {
            bookingId = notification.BookingId,
            tenantId = notification.TenantId,
            amount = notification.Amount,
            currency = notification.Currency
        });

        await _patients.DispatchAsync(
            notification.PatientId,
            "BOOKING_CONFIRMED",
            "Hospital Booking Confirmed",
            $"Your hospital booking payment of {notification.Amount:0.00} {notification.Currency} has been confirmed.",
            name => $"{name}'s hospital booking payment of {notification.Amount:0.00} {notification.Currency} has been confirmed.",
            metadata,
            ct);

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

    public Task Handle(BookingRescheduledIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleBookingRescheduledIntegrationEventAsync(notification, token), ct);

    private async Task HandleBookingRescheduledIntegrationEventAsync(BookingRescheduledIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            bookingId = notification.BookingId,
            hospitalCenterId = notification.HospitalCenterId,
            previousStartUtc = notification.PreviousStartUtc,
            newStartUtc = notification.NewStartUtc,
            reason = notification.Reason
        });

        await _patients.DispatchAsync(
            notification.PatientId,
            "BOOKING_RESCHEDULED",
            "Booking Rescheduled",
            $"Your booking has been rescheduled to {notification.NewStartUtc:yyyy-MM-dd HH:mm} UTC. Reason: {notification.Reason}",
            name => $"{name}'s booking has been rescheduled to {notification.NewStartUtc:yyyy-MM-dd HH:mm} UTC. Reason: {notification.Reason}",
            metadata,
            ct);
    }

    public Task Handle(BookingsSwappedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleBookingsSwappedIntegrationEventAsync(notification, token), ct);

    private async Task HandleBookingsSwappedIntegrationEventAsync(BookingsSwappedIntegrationEvent notification, CancellationToken ct)
    {
        await NotifySwappedAsync(notification.FirstPatientId, notification.FirstBookingId, notification.SecondBookingId, notification, ct);
        await NotifySwappedAsync(notification.SecondPatientId, notification.SecondBookingId, notification.FirstBookingId, notification, ct);
    }

    private Task NotifySwappedAsync(Guid patientId, Guid bookingId, Guid swappedWithBookingId, BookingsSwappedIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            bookingId,
            swappedWithBookingId,
            hospitalCenterId = notification.HospitalCenterId,
            reason = notification.Reason
        });

        return _patients.DispatchAsync(
            patientId,
            "BOOKINGS_SWAPPED",
            "Booking Time Updated",
            $"Your hospital booking slot has been updated. Reason: {notification.Reason}",
            name => $"{name}'s hospital booking slot has been updated. Reason: {notification.Reason}",
            metadata,
            ct);
    }

    public Task Handle(HospitalBookingCancelledIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleHospitalBookingCancelledIntegrationEventAsync(notification, token), ct);

    private async Task HandleHospitalBookingCancelledIntegrationEventAsync(HospitalBookingCancelledIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            bookingId = notification.BookingId,
            tenantId = notification.TenantId,
            isRefundEligible = notification.IsRefundEligible,
            cancelledByRole = notification.CancelledByRole,
            reason = notification.CancellationReason
        });

        await _patients.DispatchAsync(
            notification.PatientId,
            "BOOKING_CANCELLED",
            "Hospital Booking Cancelled",
            $"Your hospital booking was cancelled. Reason: {notification.CancellationReason}",
            name => $"{name}'s hospital booking was cancelled. Reason: {notification.CancellationReason}",
            metadata,
            ct);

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

        if (notification.DeskRefundPendingApproval && notification.TenantId.HasValue)
        {
            var tenantAdminIds = await GetTenantAdminUserIdsAsync(notification.TenantId.Value, ct);
            await _dispatcher.DispatchManyAsync(
                tenantAdminIds,
                "REFUND_PENDING",
                "Desk Refund Approval Required",
                "A cancelled walk-in booking paid at the desk needs your approval before the refund is handed out.",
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

    public Task Handle(ConsultationConfirmedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleConsultationConfirmedIntegrationEventAsync(notification, token), ct);

    private async Task HandleConsultationConfirmedIntegrationEventAsync(ConsultationConfirmedIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            consultationId = notification.ConsultationId,
            tenantId = notification.TenantId,
            amount = notification.Amount
        });

        // A dependent's consultation notifications reach every guardian with an open link too.
        await _patients.DispatchConsultationAsync(
            notification.ConsultationId,
            notification.PatientId,
            "CONSULTATION_CONFIRMED",
            "Consultation Confirmed",
            "Your consultation payment succeeded and the session is now active.",
            name => $"The consultation for {name} is paid and the session is now active.",
            metadata,
            ct);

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

    public Task Handle(ConsultationCancelledIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleConsultationCancelledIntegrationEventAsync(notification, token), ct);

    private async Task HandleConsultationCancelledIntegrationEventAsync(ConsultationCancelledIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            consultationId = notification.ConsultationId,
            tenantId = notification.TenantId,
            isRefundEligible = notification.IsRefundEligible,
            cancelledByRole = notification.CancelledByRole,
            reason = notification.CancellationReason
        });

        // The free-text reason reaches only the guardian who sent a dependent's request; other linked guardians are told
        // without it.
        await _patients.DispatchConsultationAsync(
            notification.ConsultationId,
            notification.PatientId,
            "CONSULTATION_CANCELLED",
            "Consultation Cancelled",
            $"Your consultation was cancelled. Reason: {notification.CancellationReason}",
            name => $"The consultation for {name} was cancelled. Reason: {notification.CancellationReason}",
            metadata,
            ct,
            name => $"The consultation for {name} was cancelled.",
            JsonSerializer.Serialize(new
            {
                consultationId = notification.ConsultationId,
                tenantId = notification.TenantId,
                isRefundEligible = notification.IsRefundEligible,
                cancelledByRole = notification.CancelledByRole
            }));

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
                                   p.ReferenceModule == ModuleNames.Consultations &&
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

    public Task Handle(PaymentConfirmationFailedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandlePaymentConfirmationFailedIntegrationEventAsync(notification, token), ct);

    private async Task HandlePaymentConfirmationFailedIntegrationEventAsync(PaymentConfirmationFailedIntegrationEvent notification, CancellationToken ct)
    {
        var payment = await _db.Payments
            .AsNoTracking()
            .Where(p => p.Id == notification.PaymentId ||
                        (p.ReferenceModule == notification.ModuleName &&
                         p.ReferenceEntityId == notification.ReferenceEntityId))
            .Select(p => new { p.Id, p.ReferenceModule, p.ReferenceEntityId, p.TenantId, p.ProviderUserId })
            .FirstOrDefaultAsync(ct);

        if (payment is null)
            throw new PaymentNotYetRecordedException(notification.ModuleName, notification.ReferenceEntityId);

        var metadata = JsonSerializer.Serialize(new
        {
            paymentId = payment.Id,
            moduleName = payment.ReferenceModule,
            referenceEntityId = payment.ReferenceEntityId,
            reason = notification.FailureReason
        });

        if (string.Equals(payment.ReferenceModule, ModuleNames.HospitalBookings, StringComparison.OrdinalIgnoreCase) &&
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
        else if (string.Equals(payment.ReferenceModule, ModuleNames.Consultations, StringComparison.OrdinalIgnoreCase) &&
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

    public Task Handle(PaymentRefundedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandlePaymentRefundedIntegrationEventAsync(notification, token), ct);

    private async Task HandlePaymentRefundedIntegrationEventAsync(PaymentRefundedIntegrationEvent notification, CancellationToken ct)
    {
        var payment = await _db.Payments
            .AsNoTracking()
            .Where(p => p.Id == notification.PaymentId)
            .Select(p => new { p.PatientId, p.Amount, p.Currency })
            .FirstOrDefaultAsync(ct);

        if (payment is null)
            return;

        var metadata = JsonSerializer.Serialize(new
        {
            paymentId = notification.PaymentId,
            referenceModule = notification.ReferenceModule,
            referenceEntityId = notification.ReferenceEntityId,
            refundReferenceId = notification.RefundReferenceId,
            refundedAtUtc = notification.RefundedAtUtc
        });

        // A hospital booking refund is a booking notification: a dependent's guardians receive it too.
        if (string.Equals(notification.ReferenceModule, ModuleNames.HospitalBookings, StringComparison.OrdinalIgnoreCase))
        {
            await _patients.DispatchAsync(
                payment.PatientId,
                "REFUND_APPROVED",
                "Refund Approved",
                $"Your refund of {payment.Amount:0.00} {payment.Currency} has been approved (Ref: {notification.RefundReferenceId}).",
                name => $"The refund of {payment.Amount:0.00} {payment.Currency} for {name}'s booking has been approved (Ref: {notification.RefundReferenceId}).",
                metadata,
                ct);
            return;
        }

        var patientUserId = await GetPatientUserIdAsync(payment.PatientId, ct);
        if (!patientUserId.HasValue)
            return;

        await _dispatcher.DispatchAsync(
            patientUserId.Value,
            "REFUND_APPROVED",
            "Refund Approved",
            $"Your refund of {payment.Amount:0.00} {payment.Currency} has been approved (Ref: {notification.RefundReferenceId}).",
            metadata,
            ct);
    }

    public Task Handle(ConsultantStatusChangedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleConsultantStatusChangedAsync(notification, token), ct);

    private async Task HandleConsultantStatusChangedAsync(ConsultantStatusChangedIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            consultantProfileId = notification.ConsultantProfileId,
            accountStatus = notification.AccountStatus,
            reason = notification.Reason
        });

        await _dispatcher.DispatchAsync(
            notification.ConsultantUserId,
            "CONSULTANT_STATUS_UPDATED",
            "Account Status Updated",
            $"Your consultant account is now '{notification.AccountStatus}'.{(string.IsNullOrWhiteSpace(notification.Reason) ? string.Empty : $" Reason: {notification.Reason}")}",
            metadata,
            ct);
    }

    public Task Handle(HospitalBookingNoShowIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleHospitalBookingNoShowIntegrationEventAsync(notification, token), ct);

    private async Task HandleHospitalBookingNoShowIntegrationEventAsync(HospitalBookingNoShowIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            bookingId = notification.BookingId,
            tenantId = notification.TenantId,
            scheduledStartUtc = notification.ScheduledStartUtc,
            isRefundEligible = false
        });

        await _patients.DispatchAsync(
            notification.PatientId,
            "BOOKING_NO_SHOW",
            "Missed Appointment",
            $"Your appointment on {notification.ScheduledStartUtc:yyyy-MM-dd HH:mm} UTC was marked as a no-show. No refund applies.",
            name => $"{name}'s appointment on {notification.ScheduledStartUtc:yyyy-MM-dd HH:mm} UTC was marked as a no-show. No refund applies.",
            metadata,
            ct);
    }

    public Task Handle(ConsultationExpiredIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleConsultationExpiredIntegrationEventAsync(notification, token), ct);

    private async Task HandleConsultationExpiredIntegrationEventAsync(ConsultationExpiredIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            consultationId = notification.ConsultationId,
            reason = notification.Reason
        });

        await _patients.DispatchConsultationAsync(
            notification.ConsultationId,
            notification.PatientId,
            "CONSULTATION_EXPIRED",
            "Consultation Request Expired",
            $"Your consultation request was cancelled by the system. Reason: {notification.Reason}",
            name => $"The consultation request for {name} was cancelled by the system. Reason: {notification.Reason}",
            metadata,
            ct,
            name => $"The consultation request for {name} was cancelled by the system.",
            JsonSerializer.Serialize(new { consultationId = notification.ConsultationId }));

        if (notification.ConsultantUserId.HasValue && notification.ConsultantUserId.Value != Guid.Empty)
        {
            await _dispatcher.DispatchAsync(
                notification.ConsultantUserId.Value,
                "CONSULTATION_EXPIRED",
                "Consultation Request Expired",
                $"A consultation request expired. Reason: {notification.Reason}",
                metadata,
                ct);
        }
    }

    public Task Handle(ConsultationRequestedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => _dispatcher.DispatchAsync(
            notification.ConsultantUserId,
            "CONSULTATION_REQUESTED",
            "New Consultation Request",
            $"A patient sent you a consultation request. It expires at {notification.ExpiresAtUtc:yyyy-MM-dd HH:mm} UTC.",
            JsonSerializer.Serialize(new { consultationId = notification.ConsultationId, expiresAtUtc = notification.ExpiresAtUtc }),
            token), ct);

    public Task Handle(ConsultationAcceptedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleConsultationAcceptedIntegrationEventAsync(notification, token), ct);

    private async Task HandleConsultationAcceptedIntegrationEventAsync(ConsultationAcceptedIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            consultationId = notification.ConsultationId,
            agreedFeeAmount = notification.AgreedFeeAmount,
            feeChanged = notification.FeeChanged
        });

        if (notification.FeeChanged)
        {
            await _patients.DispatchConsultationAsync(
                notification.ConsultationId,
                notification.PatientId,
                "CONSULTATION_FEE_CHANGED",
                "Consultation Fee Changed",
                $"The consultant accepted your request with a new fee of {notification.AgreedFeeAmount:0.00}. Approve the fee to continue to payment.",
                name => $"The consultant accepted the request for {name} with a new fee of {notification.AgreedFeeAmount:0.00}. The guardian who sent it approves the fee before payment.",
                metadata,
                ct);
            return;
        }

        await _patients.DispatchConsultationAsync(
            notification.ConsultationId,
            notification.PatientId,
            "CONSULTATION_ACCEPTED",
            "Consultation Accepted",
            "The consultant accepted your request. Proceed to payment to start the consultation.",
            name => $"The consultant accepted the request for {name}. The guardian who sent it proceeds to payment.",
            metadata,
            ct);
    }

    public Task Handle(ConsultationRejectedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleConsultationRejectedIntegrationEventAsync(notification, token), ct);

    private async Task HandleConsultationRejectedIntegrationEventAsync(ConsultationRejectedIntegrationEvent notification, CancellationToken ct)
    {
        await _patients.DispatchConsultationAsync(
            notification.ConsultationId,
            notification.PatientId,
            "CONSULTATION_REJECTED",
            "Consultation Request Declined",
            "The consultant declined your consultation request. No payment was taken.",
            name => $"The consultant declined the consultation request for {name}. No payment was taken.",
            JsonSerializer.Serialize(new { consultationId = notification.ConsultationId }),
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

    public Task Handle(TenantModulesChangedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleTenantModulesChangedAsync(notification, token), ct);

    // Expiry after the grace period goes to the tenant's admins and the platform owners; every other change (payment,
    // void, suspension, removal, plan, grace period start) to the tenant's admins as SUBSCRIPTION_UPDATED.
    private async Task HandleTenantModulesChangedAsync(TenantModulesChangedIntegrationEvent notification, CancellationToken ct)
    {
        var metadata = JsonSerializer.Serialize(new
        {
            targetType = SubscriptionTargetTypes.Tenant,
            targetId = notification.TenantId,
            changeKind = notification.ChangeKind,
            modules = notification.Modules.Select(m => new { module = m.Module, state = m.State, paidThroughUtc = m.PaidThroughUtc }),
            reason = notification.Reason
        });
        var tenantAdmins = await GetTenantAdminUserIdsAsync(notification.TenantId, ct);

        if (notification.ChangeKind == TenantModuleChangeKinds.Expired)
        {
            var expired = string.Join(", ", notification.Modules.Where(m => m.State == nameof(SubscriptionModuleState.Expired)).Select(m => m.Module));
            await _dispatcher.DispatchManyAsync(
                tenantAdmins.Concat(await GetSuperAdminUserIdsAsync(ct)),
                "SUBSCRIPTION_EXPIRED",
                "Subscription Expired",
                $"The subscription for {expired} has expired after the grace period; the module is now read-only.",
                metadata,
                ct);
            return;
        }

        await _dispatcher.DispatchManyAsync(
            tenantAdmins,
            "SUBSCRIPTION_UPDATED",
            "Subscription Status Updated",
            $"Your subscription was updated ({notification.ChangeKind}).{(string.IsNullOrWhiteSpace(notification.Reason) ? string.Empty : $" Reason: {notification.Reason}")}",
            metadata,
            ct);
    }

    public Task Handle(SubscriptionRenewalDueIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(NotificationEventHandlers), token => HandleSubscriptionRenewalDueAsync(notification, token), ct);

    private async Task HandleSubscriptionRenewalDueAsync(SubscriptionRenewalDueIntegrationEvent notification, CancellationToken ct)
    {
        var recipients = (await GetTenantAdminUserIdsAsync(notification.TenantId, ct)).Concat(await GetSuperAdminUserIdsAsync(ct));
        await _dispatcher.DispatchManyAsync(
            recipients,
            "SUBSCRIPTION_RENEWAL_DUE",
            "Subscription Renewal Due",
            $"The subscription for {notification.Module} ends on {notification.PaidThroughUtc:yyyy-MM-dd} (in {notification.DaysBefore} day(s)).",
            JsonSerializer.Serialize(new
            {
                tenantId = notification.TenantId,
                module = notification.Module,
                paidThroughUtc = notification.PaidThroughUtc,
                daysBefore = notification.DaysBefore
            }),
            ct);
    }

    private async Task<IReadOnlyList<Guid>> GetSuperAdminUserIdsAsync(CancellationToken ct)
        => await _db.Users
            .AsNoTracking()
            .Where(u => !u.IsDeleted && u.IsActive && u.Role == UserRole.SuperAdmin)
            .Select(u => u.Id)
            .ToListAsync(ct);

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
