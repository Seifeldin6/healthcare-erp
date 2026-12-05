using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Events;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Handlers;

public sealed class PaymentRefundedHandler : INotificationHandler<PaymentRefundedIntegrationEvent>
{
    private readonly HospitalBookingsDbContext _db;

    public PaymentRefundedHandler(HospitalBookingsDbContext db)
    {
        _db = db;
    }

    public async Task Handle(PaymentRefundedIntegrationEvent notification, CancellationToken ct)
    {
        if (!string.Equals(notification.ReferenceModule, "HospitalBookings", StringComparison.OrdinalIgnoreCase))
            return;

        await _db.Bookings
            .Where(b => b.Id == notification.ReferenceEntityId &&
                        !b.IsDeleted &&
                        b.PaymentStatus == BookingPaymentStatus.RefundPending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(b => b.PaymentStatus, BookingPaymentStatus.Refunded)
                .SetProperty(b => b.UpdatedAt, notification.RefundedAtUtc), ct);
    }
}
