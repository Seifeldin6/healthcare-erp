using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.OwnerConsole;

// Core's share of tenant usage: staff sign-ins (a new refresh-token family is one sign-in), staff active that day (signed
// in or refreshed a session) and the bytes stored in the tenant's storage partition when the snapshot runs.
public sealed class CoreTenantUsageReader : ITenantUsageReader
{
    private readonly CoreDbContext _db;

    public CoreTenantUsageReader(CoreDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<TenantUsageCounts>> GetDailyUsageAsync(DateOnly date, CancellationToken ct = default)
    {
        var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = start.AddDays(1);

        var tokens =
            from rt in _db.RefreshTokens.AsNoTracking()
            join u in _db.Users.AsNoTracking() on rt.UserId equals u.Id
            where rt.CreatedAtUtc >= start && rt.CreatedAtUtc < end && u.TenantId != null && u.Role != UserRole.Patient
            select new { TenantId = u.TenantId!.Value, rt.UserId, rt.FamilyId, rt.CreatedAtUtc };

        var active = await tokens
            .GroupBy(t => t.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Select(x => x.UserId).Distinct().Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var signIns = await tokens
            .Where(t => !_db.RefreshTokens.Any(o => o.FamilyId == t.FamilyId && o.CreatedAtUtc < t.CreatedAtUtc))
            .GroupBy(t => t.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var storage = await _db.StoredFiles.AsNoTracking()
            .Where(f => f.PartitionKind == StoragePartitionKind.Tenant && MediaFileService.QuotaStatuses.Contains(f.Status))
            .GroupBy(f => f.PartitionId)
            .Select(g => new { TenantId = g.Key, Bytes = g.Sum(f => f.SizeBytes ?? f.DeclaredSizeBytes) })
            .ToDictionaryAsync(x => x.TenantId, x => x.Bytes, ct);

        return active.Keys.Union(signIns.Keys).Union(storage.Keys)
            .Select(tenantId => new TenantUsageCounts(
                tenantId,
                ActiveStaffUsers: active.GetValueOrDefault(tenantId),
                SignIns: signIns.GetValueOrDefault(tenantId),
                StorageBytes: storage.GetValueOrDefault(tenantId)))
            .ToList();
    }
}
