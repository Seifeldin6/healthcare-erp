using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

public sealed class HospitalBookingPaidHandler : INotificationHandler<HospitalBookingPaidIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public HospitalBookingPaidHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(HospitalBookingPaidIntegrationEvent notification, CancellationToken cancellationToken)
        => _db.HandleOnceAsync(notification, nameof(HospitalBookingPaidHandler), token => HandleHospitalBookingPaidIntegrationEventAsync(notification, token), cancellationToken);

    private async Task HandleHospitalBookingPaidIntegrationEventAsync(HospitalBookingPaidIntegrationEvent notification, CancellationToken cancellationToken)
    {
        // A booking is charged at most once (the booking id is the gateway idempotency key), so any payment already
        // recorded for the booking, or for the same gateway charge, means this event was applied.
        var exists = await _db.Payments
            .AsNoTracking()
            .AnyAsync(p => (notification.PaymentId.HasValue && p.Id == notification.PaymentId.Value) ||
                           (p.ReferenceModule == ModuleNames.HospitalBookings && p.ReferenceEntityId == notification.BookingId) ||
                           (notification.GatewayTransactionId != null && p.GatewayTransactionId == notification.GatewayTransactionId),
                cancellationToken);

        if (exists)
        {
            // The stale-charge sweeper records the review row without a transaction id; a capture that finishes later
            // still brings the id, which the refund needs.
            if (notification.GatewayTransactionId is { } lateTransactionId)
                await AttachLateTransactionIdAsync(notification, lateTransactionId, cancellationToken);
            return;
        }

        var payment = Payment.Create(
            notification.PaymentId ?? Guid.NewGuid(),
            notification.PatientId,
            notification.TenantId,
            notification.BookingId,
            referenceModule: ModuleNames.HospitalBookings,
            notification.Amount,
            notification.Currency,
            gatewayProvider: notification.GatewayProvider,
            gatewayTransactionId: notification.GatewayTransactionId,
            providerUserId: notification.DoctorUserId);

        if (notification.IsConfirmed && notification.GatewayTransactionId is { } transactionId)
        {
            payment.MarkAsPaid(transactionId);
        }
        else
        {
            // The charge may have been captured without a confirmed booking: it is recorded straight into manual review,
            // independent of the order in which the cancellation event arrives.
            var reason = notification.FailureReason ?? "Charge outcome needs review: the booking was not confirmed.";
            payment.MarkRequiresManualReview(reason);
            _db.AuditLogs.Add(AuditLog.Create(
                null,
                notification.TenantId,
                ModuleNames.Core,
                "Payment",
                payment.Id.ToString(),
                AuditActionType.PaymentRequiresManualReview,
                null,
                JsonSerializer.Serialize(new { Status = PaymentStatus.RequiresManualReview.ToString(), notification.GatewayTransactionId, notification.BookingId }),
                reason));
        }

        _db.Payments.Add(payment);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task AttachLateTransactionIdAsync(HospitalBookingPaidIntegrationEvent notification, string transactionId, CancellationToken ct)
    {
        var target = await _db.Payments
            .Where(p => p.ReferenceModule == ModuleNames.HospitalBookings &&
                        p.ReferenceEntityId == notification.BookingId &&
                        p.Status == PaymentStatus.RequiresManualReview &&
                        p.GatewayTransactionId == null)
            .Select(p => new { p.Id, p.TenantId })
            .FirstOrDefaultAsync(ct);
        if (target is null)
            return;

        var updated = await _db.Payments
            .Where(p => p.Id == target.Id && p.Status == PaymentStatus.RequiresManualReview && p.GatewayTransactionId == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.GatewayTransactionId, transactionId)
                .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow), ct);
        if (updated == 0)
            return;

        _db.AuditLogs.Add(AuditLog.Create(
            null,
            target.TenantId,
            ModuleNames.Core,
            "Payment",
            target.Id.ToString(),
            AuditActionType.PaymentTransactionReconciled,
            null,
            JsonSerializer.Serialize(new { GatewayTransactionId = transactionId, notification.BookingId, Source = "LateCapture" }),
            notification.FailureReason));
        await _db.SaveChangesAsync(ct);
    }
}
