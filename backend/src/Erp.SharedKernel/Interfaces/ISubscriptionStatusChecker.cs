namespace Erp.SharedKernel.Interfaces;

public interface ISubscriptionStatusChecker
{
    Task<bool> IsTenantSubscriptionActiveAsync(Guid tenantId, CancellationToken ct = default);
    Task<bool> TenantExistsAsync(Guid tenantId, CancellationToken ct = default);
}
