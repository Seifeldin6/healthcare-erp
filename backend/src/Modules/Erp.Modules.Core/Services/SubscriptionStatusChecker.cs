using Erp.Modules.Core.Data;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

// Kept for the existing HospitalBookings checks: "active" now means the tenant is active and its HospitalBookings
// access is Enabled (paid, or inside the grace period). New code uses ITenantModuleAccess.
public sealed class SubscriptionStatusChecker : ISubscriptionStatusChecker
{
    private readonly CoreDbContext _db;
    private readonly ITenantModuleAccess _moduleAccess;

    public SubscriptionStatusChecker(CoreDbContext db, ITenantModuleAccess moduleAccess)
    {
        _db = db;
        _moduleAccess = moduleAccess;
    }

    public async Task<bool> IsTenantSubscriptionActiveAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (!await _db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId && t.IsActive && !t.IsDeleted, ct))
            return false;

        return await _moduleAccess.GetAccessAsync(tenantId, ModuleNames.HospitalBookings, ct) == ModuleAccess.Enabled;
    }

    public Task<bool> TenantExistsAsync(Guid tenantId, CancellationToken ct = default)
        => _db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId && !t.IsDeleted, ct);
}
