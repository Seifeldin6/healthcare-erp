using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

// A confirmed online booking is the patient's own act in the app, so it approves the tenant for cross-tenant history as a
// revocable SelfBooked row. A new online booking after a revoke approves the tenant again; an active approval of any
// source is left as it is. A concurrent insert hits the unique active index and the retried message finds the winner.
public sealed class OnlineBookingConfirmedHandler : INotificationHandler<OnlineBookingConfirmedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public OnlineBookingConfirmedHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(OnlineBookingConfirmedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(OnlineBookingConfirmedHandler), async token =>
        {
            if (await _db.PatientTenantHistoryApprovals.AnyAsync(
                    a => a.PatientId == notification.PatientId && a.TenantId == notification.TenantId && a.RevokedAtUtc == null, token))
                return;

            _db.PatientTenantHistoryApprovals.Add(PatientTenantHistoryApproval.GrantBySelfBooking(
                notification.PatientId, notification.TenantId, notification.BookedByUserId, notification.ConfirmedAtUtc));
        }, ct);
}
