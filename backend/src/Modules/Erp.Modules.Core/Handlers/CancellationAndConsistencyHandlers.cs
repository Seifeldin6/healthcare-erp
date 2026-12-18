using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Payouts;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Handlers;

public sealed class CancellationAndConsistencyHandlers :
    INotificationHandler<ConsultationCancelledIntegrationEvent>,
    INotificationHandler<HospitalBookingCancelledIntegrationEvent>,
    INotificationHandler<PaymentConfirmationFailedIntegrationEvent>
{
    private readonly CoreDbContext _db;
    private readonly PayoutOptions _payouts;

    public CancellationAndConsistencyHandlers(CoreDbContext db, IOptions<PayoutOptions> payouts)
    {
        _db = db;
        _payouts = payouts.Value;
    }

    public Task Handle(ConsultationCancelledIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(CancellationAndConsistencyHandlers), token => HandleConsultationCancelledIntegrationEventAsync(notification, token), ct);

    // A cancellation without a refund is a final state: the consultant's earnings start their payout hold from it (a
    // refund the consultant still issues later reverses them).
    private async Task HandleConsultationCancelledIntegrationEventAsync(ConsultationCancelledIntegrationEvent notification, CancellationToken ct)
    {
        var keptPaymentId = await HandleCancellationRefundAsync(
            ModuleNames.Consultations,
            notification.ConsultationId,
            notification.PaymentId,
            notification.IsRefundEligible,
            notification.CancelledByUserId,
            notification.CancelledByRole,
            notification.CancellationReason,
            paymentMustExist: false,
            ct);

        if (keptPaymentId.HasValue)
            await ConsultantLedger.ScheduleReleaseAsync(_db, keptPaymentId.Value, notification.OccurredAtUtc.AddDays(_payouts.HoldDays), DateTimeOffset.UtcNow, ct);
    }

    public Task Handle(HospitalBookingCancelledIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(CancellationAndConsistencyHandlers), token => HandleHospitalBookingCancelledIntegrationEventAsync(notification, token), ct);

    private async Task HandleHospitalBookingCancelledIntegrationEventAsync(HospitalBookingCancelledIntegrationEvent notification, CancellationToken ct)
    {
        if (!notification.IsOnlinePayment)
            return;

        // IsOnlinePayment means the booking was paid online, so Core must hold its payment; if the paid event has not been
        // applied yet (it failed once and waits for its retry), this message is retried too instead of completing as a no-op.
        await HandleCancellationRefundAsync(
            ModuleNames.HospitalBookings,
            notification.BookingId,
            notification.PaymentId,
            notification.IsRefundEligible,
            notification.CancelledByUserId,
            notification.CancelledByRole,
            notification.CancellationReason,
            paymentMustExist: true,
            ct);
    }

    public Task Handle(PaymentConfirmationFailedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(CancellationAndConsistencyHandlers), token => HandlePaymentConfirmationFailedIntegrationEventAsync(notification, token), ct);

    private async Task HandlePaymentConfirmationFailedIntegrationEventAsync(PaymentConfirmationFailedIntegrationEvent notification, CancellationToken ct)
    {
        // By id only: a consultation can also have an older Failed row (a declined first attempt) that must never be picked.
        var payment = await _db.Payments.FirstOrDefaultAsync(
            p => p.Id == notification.PaymentId &&
                 p.ReferenceModule == notification.ModuleName && p.ReferenceEntityId == notification.ReferenceEntityId,
            ct);

        // The payment row is always written before this event is raised; a missing row means its own event is still pending.
        if (payment is null)
            throw new PaymentNotYetRecordedException(notification.ModuleName, notification.ReferenceEntityId);

        if (payment.Status is not (PaymentStatus.Paid or PaymentStatus.Completed))
            return;

        var oldJson = JsonSerializer.Serialize(new { Status = payment.Status.ToString() });
        payment.MarkRequiresManualReview(notification.FailureReason);

        _db.AuditLogs.Add(AuditLog.Create(
            null,
            payment.TenantId,
            ModuleNames.Core,
            "Payment",
            payment.Id.ToString(),
            AuditActionType.PaymentRequiresManualReview,
            oldJson,
            JsonSerializer.Serialize(new { Status = payment.Status.ToString(), payment.ManualReviewReason }),
            notification.FailureReason));

        await _db.SaveChangesAsync(ct);
    }

    // Returns the payment id when a paid payment is kept (cancellation without a refund), otherwise null.
    private async Task<Guid?> HandleCancellationRefundAsync(
        string referenceModule,
        Guid referenceEntityId,
        Guid? paymentId,
        bool isRefundEligible,
        Guid cancelledByUserId,
        string cancelledByRole,
        string cancellationReason,
        bool paymentMustExist,
        CancellationToken ct)
    {
        var payment = await _db.Payments.FirstOrDefaultAsync(
            p => (paymentId.HasValue && p.Id == paymentId.Value) ||
                 (p.ReferenceModule == referenceModule && p.ReferenceEntityId == referenceEntityId && p.Status != PaymentStatus.Failed),
            ct);

        if (payment is null)
        {
            if (paymentMustExist)
                throw new PaymentNotYetRecordedException(referenceModule, referenceEntityId);
            return null;
        }

        // Pending, manual review, refund in progress or refunded: nothing to decide here.
        if (payment.Status is not (PaymentStatus.Paid or PaymentStatus.Completed))
            return null;

        var oldJson = JsonSerializer.Serialize(new { Status = payment.Status.ToString() });

        if (isRefundEligible)
        {
            payment.MarkRefundPending(cancellationReason);
            _db.AuditLogs.Add(AuditLog.Create(
                cancelledByUserId,
                payment.TenantId,
                ModuleNames.Core,
                "Payment",
                payment.Id.ToString(),
                AuditActionType.Update,
                oldJson,
                JsonSerializer.Serialize(new { Status = payment.Status.ToString(), CancelledByRole = cancelledByRole }),
                cancellationReason));
        }
        else
        {
            _db.AuditLogs.Add(AuditLog.Create(
                cancelledByUserId,
                payment.TenantId,
                ModuleNames.Core,
                "Payment",
                payment.Id.ToString(),
                AuditActionType.NoRefundCancellation,
                oldJson,
                JsonSerializer.Serialize(new { Status = payment.Status.ToString(), IsRefundEligible = false, CancelledByRole = cancelledByRole }),
                cancellationReason));
        }

        await _db.SaveChangesAsync(ct);
        return isRefundEligible ? null : payment.Id;
    }
}

// Transient ordering condition, not a business outcome: the message is retried with backoff until the payment exists.
public sealed class PaymentNotYetRecordedException(string module, Guid referenceEntityId)
    : Exception($"No payment is recorded yet for {module} reference {referenceEntityId}.");
