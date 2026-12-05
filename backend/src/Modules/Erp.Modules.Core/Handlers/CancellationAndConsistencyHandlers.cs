using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Events;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

public sealed class CancellationAndConsistencyHandlers :
    INotificationHandler<ConsultationCancelledIntegrationEvent>,
    INotificationHandler<HospitalBookingCancelledIntegrationEvent>,
    INotificationHandler<PaymentConfirmationFailedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public CancellationAndConsistencyHandlers(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(ConsultationCancelledIntegrationEvent notification, CancellationToken ct)
        => HandleCancellationRefundAsync(
            "Consultations",
            notification.ConsultationId,
            notification.PaymentId,
            notification.IsRefundEligible,
            notification.CancelledByUserId,
            notification.CancelledByRole,
            notification.CancellationReason,
            ct);

    public Task Handle(HospitalBookingCancelledIntegrationEvent notification, CancellationToken ct)
    {
        if (!notification.IsOnlinePayment)
            return Task.CompletedTask;

        return HandleCancellationRefundAsync(
            "HospitalBookings",
            notification.BookingId,
            notification.PaymentId,
            notification.IsRefundEligible,
            notification.CancelledByUserId,
            notification.CancelledByRole,
            notification.CancellationReason,
            ct);
    }

    public async Task Handle(PaymentConfirmationFailedIntegrationEvent notification, CancellationToken ct)
    {
        var payment = await _db.Payments.FirstOrDefaultAsync(
            p => p.Id == notification.PaymentId ||
                 (p.ReferenceModule == notification.ModuleName && p.ReferenceEntityId == notification.ReferenceEntityId),
            ct);

        if (payment is null)
            return;

        if (payment.Status is not (PaymentStatus.Paid or PaymentStatus.Completed))
            return;

        var oldJson = JsonSerializer.Serialize(new { Status = payment.Status.ToString() });
        payment.MarkRequiresManualReview(notification.FailureReason);

        _db.AuditLogs.Add(AuditLog.Create(
            null,
            payment.TenantId,
            "Core",
            "Payment",
            payment.Id.ToString(),
            AuditActionType.PaymentRequiresManualReview,
            oldJson,
            JsonSerializer.Serialize(new { Status = payment.Status.ToString(), payment.ManualReviewReason }),
            notification.FailureReason));

        await _db.SaveChangesAsync(ct);
    }

    private async Task HandleCancellationRefundAsync(
        string referenceModule,
        Guid referenceEntityId,
        Guid? paymentId,
        bool isRefundEligible,
        Guid cancelledByUserId,
        string cancelledByRole,
        string cancellationReason,
        CancellationToken ct)
    {
        var payment = await _db.Payments.FirstOrDefaultAsync(
            p => ((paymentId.HasValue && p.Id == paymentId.Value) ||
                  (p.ReferenceModule == referenceModule && p.ReferenceEntityId == referenceEntityId)) &&
                 (p.Status == PaymentStatus.Paid || p.Status == PaymentStatus.Completed),
            ct);

        if (payment is null)
            return;

        var oldJson = JsonSerializer.Serialize(new { Status = payment.Status.ToString() });

        if (isRefundEligible)
        {
            payment.MarkRefundPending(cancellationReason);
            _db.AuditLogs.Add(AuditLog.Create(
                cancelledByUserId,
                payment.TenantId,
                "Core",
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
                "Core",
                "Payment",
                payment.Id.ToString(),
                AuditActionType.NoRefundCancellation,
                oldJson,
                JsonSerializer.Serialize(new { Status = payment.Status.ToString(), IsRefundEligible = false, CancelledByRole = cancelledByRole }),
                cancellationReason));
        }

        await _db.SaveChangesAsync(ct);
    }
}
