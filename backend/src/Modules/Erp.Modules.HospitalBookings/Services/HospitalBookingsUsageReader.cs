using Erp.Modules.HospitalBookings.Data;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Services;

// Bookings created and visits completed per tenant on one UTC day, counted in SQL; no patient or clinical field is read.
public sealed class HospitalBookingsUsageReader : ITenantUsageReader
{
    private readonly HospitalBookingsDbContext _db;

    public HospitalBookingsUsageReader(HospitalBookingsDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<TenantUsageCounts>> GetDailyUsageAsync(DateOnly date, CancellationToken ct = default)
    {
        var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = start.AddDays(1);

        var bookings = await (
                from b in _db.Bookings.AsNoTracking()
                join h in _db.HospitalCenters.AsNoTracking() on b.HospitalCenterId equals h.Id
                where b.BookedAtUtc >= start && b.BookedAtUtc < end
                group b by h.TenantId into g
                select new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var visits = await (
                from v in _db.ClinicalVisits.AsNoTracking()
                join h in _db.HospitalCenters.AsNoTracking() on v.HospitalCenterId equals h.Id
                where v.IsCompleted && v.CompletedAtUtc >= start && v.CompletedAtUtc < end
                group v by h.TenantId into g
                select new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        return bookings.Keys.Union(visits.Keys)
            .Select(tenantId => new TenantUsageCounts(
                tenantId,
                BookingsCreated: bookings.GetValueOrDefault(tenantId),
                VisitsCompleted: visits.GetValueOrDefault(tenantId)))
            .ToList();
    }
}
