namespace Erp.SharedKernel.Interfaces;

// One module's share of a tenant's usage on one UTC day; the snapshot job adds the shares of every module. Counts only:
// no patient, doctor or clinical dimension ever leaves the module.
public sealed record TenantUsageCounts(
    Guid TenantId,
    int ActiveStaffUsers = 0,
    int SignIns = 0,
    int BookingsCreated = 0,
    int VisitsCompleted = 0,
    int ConsultationsCompleted = 0,
    long StorageBytes = 0);

// Implemented by every module that has tenant activity (Core, HospitalBookings, Consultations).
public interface ITenantUsageReader
{
    // Rows only for tenants with a non-zero count; the day is [date 00:00 UTC, next day 00:00 UTC).
    Task<IReadOnlyList<TenantUsageCounts>> GetDailyUsageAsync(DateOnly date, CancellationToken ct = default);
}
