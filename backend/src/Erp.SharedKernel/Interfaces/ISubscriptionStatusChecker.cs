namespace Erp.SharedKernel.Interfaces;

public interface ISubscriptionStatusChecker
{
    Task<bool> IsTenantSubscriptionActiveAsync(Guid tenantId, CancellationToken ct = default);
}
