using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Events;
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

    public async Task Handle(TenantProvisionedIntegrationEvent notification, CancellationToken ct)
    {
        var exists = await _db.HospitalCenters
            .AsNoTracking()
            .AnyAsync(h => h.TenantId == notification.TenantId && !h.IsDeleted, ct);

        if (exists)
            return;

        var centerType = string.Equals(notification.TenantType, "Clinic", StringComparison.OrdinalIgnoreCase)
            ? HospitalCenterType.Clinic
            : HospitalCenterType.Hospital;

        var center = HospitalCenter.Create(
            notification.TenantId,
            notification.TenantName,
            centerType,
            address: null,
            phone: null,
            allowReceptionRescheduleOrSwap: false);

        _db.HospitalCenters.Add(center);
        await _db.SaveChangesAsync(ct);
    }
}
