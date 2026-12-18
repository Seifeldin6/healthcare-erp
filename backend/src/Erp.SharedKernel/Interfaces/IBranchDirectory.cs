namespace Erp.SharedKernel.Interfaces;

// A branch is a HospitalCenter today; tenants without HospitalBookings have no branches.
public sealed record BranchInfo(Guid Id, Guid TenantId, string Name, string CenterType, bool IsActive);

public interface IBranchDirectory
{
    Task<IReadOnlyList<BranchInfo>> ListBranchesAsync(Guid tenantId, CancellationToken ct = default);

    Task<BranchInfo?> GetBranchAsync(Guid branchId, CancellationToken ct = default);
}
