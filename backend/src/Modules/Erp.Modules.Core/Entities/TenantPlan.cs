using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

// A tenant's plan: storage quota and upload rates for the tenant's storage partition, and the tenant's API request rate.
// An empty limit uses the platform default (Media:*, RateLimiting:TenantRequestsPerMinute). MaxBranches, MaxActiveStaff and MaxBeds are reserved for size-based pricing and enforced nowhere
// until the owner decides it.
public class TenantPlan : BaseEntity
{
    public static readonly Guid BasicPlanId = Guid.Parse("7a1f0000-0000-4000-8000-000000000001");
    public static readonly Guid ProPlanId = Guid.Parse("7a1f0000-0000-4000-8000-000000000002");
    public static readonly Guid EnterprisePlanId = Guid.Parse("7a1f0000-0000-4000-8000-000000000003");

    public string Code { get; private set; } = default!;
    public string Name { get; private set; } = default!;
    public long? StorageQuotaBytes { get; private set; }
    public int? UploadsPerMinutePerTenant { get; private set; }
    public int? UploadsPerMinutePerUser { get; private set; }
    // API requests per minute for the whole tenant on each API instance; empty uses RateLimiting:TenantRequestsPerMinute.
    public int? ApiRequestsPerMinute { get; private set; }
    public int? MaxBranches { get; private set; }
    public int? MaxActiveStaff { get; private set; }
    public int? MaxBeds { get; private set; }
    public bool IsDefault { get; private set; }

    private TenantPlan() { }

    public static TenantPlan Create(Guid id, string code, string name, DateTimeOffset now)
        => new() { Id = id, Code = code, Name = name, CreatedAt = now, UpdatedAt = now };

    public void Update(
        string name,
        long? storageQuotaBytes,
        int? uploadsPerMinutePerTenant,
        int? uploadsPerMinutePerUser,
        int? maxBranches,
        int? maxActiveStaff,
        int? maxBeds,
        int? apiRequestsPerMinute,
        DateTimeOffset now)
    {
        Name = name;
        StorageQuotaBytes = storageQuotaBytes;
        UploadsPerMinutePerTenant = uploadsPerMinutePerTenant;
        UploadsPerMinutePerUser = uploadsPerMinutePerUser;
        ApiRequestsPerMinute = apiRequestsPerMinute;
        MaxBranches = maxBranches;
        MaxActiveStaff = maxActiveStaff;
        MaxBeds = maxBeds;
        UpdatedAt = now;
    }

    public void SetDefault(bool isDefault, DateTimeOffset now)
    {
        IsDefault = isDefault;
        UpdatedAt = now;
    }
}
