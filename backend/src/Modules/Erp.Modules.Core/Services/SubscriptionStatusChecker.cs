using Erp.Modules.Core.Data;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

public sealed class SubscriptionStatusChecker : ISubscriptionStatusChecker
{
    private readonly CoreDbContext _db;

    public SubscriptionStatusChecker(CoreDbContext db)
    {
        _db = db;
    }

    public async Task<bool> IsTenantSubscriptionActiveAsync(Guid tenantId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        var tenant = await _db.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId && !t.IsDeleted)
            .Select(t => new { t.IsActive, t.SubscriptionStatus, t.SubscriptionExpiresAtUtc })
            .FirstOrDefaultAsync(ct);

        if (tenant is null || !tenant.IsActive)
            return false;

        if (tenant.SubscriptionStatus != SubscriptionStatus.Active)
            return false;

        if (tenant.SubscriptionExpiresAtUtc.HasValue && tenant.SubscriptionExpiresAtUtc.Value <= now)
            return false;

        return true;
    }
}
