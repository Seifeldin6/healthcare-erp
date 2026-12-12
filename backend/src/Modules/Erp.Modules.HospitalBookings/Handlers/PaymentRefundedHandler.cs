using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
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

    public Task Handle(PaymentRefundedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PaymentRefundedHandler), token => HandlePaymentRefundedIntegrationEventAsync(notification, token), ct);

    private async Task HandlePaymentRefundedIntegrationEventAsync(PaymentRefundedIntegrationEvent notification, CancellationToken ct)
    {
        if (!string.Equals(notification.ReferenceModule, ModuleNames.HospitalBookings, StringComparison.OrdinalIgnoreCase))
            return;

        var refunded = await _db.Bookings
            .Where(b => b.Id == notification.ReferenceEntityId &&
                        !b.IsDeleted &&
                        b.PaymentStatus == BookingPaymentStatus.RefundPending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(b => b.PaymentStatus, BookingPaymentStatus.Refunded)
                .SetProperty(b => b.RefundedAtUtc, notification.RefundedAtUtc)
                .SetProperty(b => b.UpdatedAt, notification.RefundedAtUtc), ct);
        if (refunded == 0)
            return;

        // The refunded booking's chargeable item is withdrawn in the same transaction as the refund.
        var tenantId = await _db.Bookings.AsNoTracking()
            .Where(b => b.Id == notification.ReferenceEntityId)
            .Join(_db.HospitalCenters.IgnoreQueryFilters(), b => b.HospitalCenterId, h => h.Id, (b, h) => h.TenantId)
            .FirstAsync(ct);
        _db.AddIntegrationEvent(OutpatientCharges.Refunded(notification.ReferenceEntityId, tenantId, null, notification.RefundedAtUtc));
    }
}
