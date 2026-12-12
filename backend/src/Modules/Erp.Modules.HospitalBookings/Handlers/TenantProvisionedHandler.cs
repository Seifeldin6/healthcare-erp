using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Handlers;

public sealed class TenantProvisionedHandler : INotificationHandler<TenantProvisionedIntegrationEvent>
{
    private readonly HospitalBookingsDbContext _db;

    public TenantProvisionedHandler(HospitalBookingsDbContext db)
    {
        _db = db;
    }

    public Task Handle(TenantProvisionedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(TenantProvisionedHandler), async token =>
        {
            // A tenant may own several centers, so no unique index can stop two provisioning events (original and a
            // re-provision) from both creating one; the per-tenant lock serializes them and the second sees the first.
            var lockKey = BitConverter.ToInt64(notification.TenantId.ToByteArray(), 0);
            await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})", token);

            if (await _db.HospitalCenters.AsNoTracking().AnyAsync(h => h.TenantId == notification.TenantId && !h.IsDeleted, token))
                return;

            var centerType = notification.TenantType == TenantType.Clinic ? HospitalCenterType.Clinic : HospitalCenterType.Hospital;
            _db.HospitalCenters.Add(HospitalCenter.Create(
                notification.TenantId,
                notification.TenantName,
                centerType,
                address: null,
                phone: null,
                allowReceptionRescheduleOrSwap: false));
        }, ct);
}
