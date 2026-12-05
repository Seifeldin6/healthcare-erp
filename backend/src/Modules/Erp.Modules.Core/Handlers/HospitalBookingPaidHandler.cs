using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Events;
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

    public async Task Handle(HospitalBookingPaidIntegrationEvent notification, CancellationToken cancellationToken)
    {
        var exists = await _db.Payments
            .AsNoTracking()
            .AnyAsync(p => (notification.PaymentId.HasValue && p.Id == notification.PaymentId.Value) ||
                           (p.ReferenceModule == "HospitalBookings" && p.ReferenceEntityId == notification.BookingId),
                cancellationToken);

        if (exists)
            return;

        var payment = notification.PaymentId.HasValue
            ? Payment.Create(
                notification.PaymentId.Value,
                notification.PatientId,
                notification.TenantId,
                notification.BookingId,
                referenceModule: "HospitalBookings",
                notification.Amount,
                notification.Currency,
                gatewayProvider: "MockGateway",
                gatewayTransactionId: notification.GatewayTransactionId,
                providerUserId: notification.DoctorUserId)
            : Payment.Create(
                notification.PatientId,
                notification.TenantId,
                notification.BookingId,
                referenceModule: "HospitalBookings",
                notification.Amount,
                notification.Currency,
                gatewayProvider: "MockGateway",
                gatewayTransactionId: notification.GatewayTransactionId,
                providerUserId: notification.DoctorUserId);

        payment.MarkAsPaid(notification.GatewayTransactionId);
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync(cancellationToken);
    }
}
