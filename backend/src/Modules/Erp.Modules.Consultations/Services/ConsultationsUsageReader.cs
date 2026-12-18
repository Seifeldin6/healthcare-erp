using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Services;

// Consultations of tenant-affiliated consultants completed per tenant on one UTC day (independent consultants have no
// tenant and are not tenant usage). Counts only.
public sealed class ConsultationsUsageReader : ITenantUsageReader
{
    private readonly ConsultationsDbContext _db;

    public ConsultationsUsageReader(ConsultationsDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<TenantUsageCounts>> GetDailyUsageAsync(DateOnly date, CancellationToken ct = default)
    {
        var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = start.AddDays(1);

        var rows = await _db.Consultations.AsNoTracking()
            .Where(c => c.TenantId != null &&
                        c.Status == ConsultationStatus.Completed &&
                        c.CompletedAtUtc >= start && c.CompletedAtUtc < end)
            .GroupBy(c => c.TenantId!.Value)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return rows.Select(r => new TenantUsageCounts(r.TenantId, ConsultationsCompleted: r.Count)).ToList();
    }
}
