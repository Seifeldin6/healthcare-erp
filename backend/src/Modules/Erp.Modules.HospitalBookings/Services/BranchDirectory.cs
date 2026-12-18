using Erp.Modules.HospitalBookings.Data;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Services;

// Branches are the tenant's hospital centers (deleted centers excluded by the query filter).
public sealed class BranchDirectory : IBranchDirectory
{
    private readonly HospitalBookingsDbContext _db;

    public BranchDirectory(HospitalBookingsDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<BranchInfo>> ListBranchesAsync(Guid tenantId, CancellationToken ct = default)
        => await _db.HospitalCenters.AsNoTracking()
            .Where(h => h.TenantId == tenantId)
            .OrderBy(h => h.Name)
            .ThenBy(h => h.Id)
            .Select(h => new BranchInfo(h.Id, h.TenantId, h.Name, h.CenterType.ToString(), h.IsActive))
            .ToListAsync(ct);

    public Task<BranchInfo?> GetBranchAsync(Guid branchId, CancellationToken ct = default)
        => _db.HospitalCenters.AsNoTracking()
            .Where(h => h.Id == branchId)
            .Select(h => new BranchInfo(h.Id, h.TenantId, h.Name, h.CenterType.ToString(), h.IsActive))
            .FirstOrDefaultAsync(ct);
}
