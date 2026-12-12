namespace Erp.SharedKernel.Interfaces;

// The tenant's refund approval mode as other modules need it. True only in the "Reception allowed" mode; in "TenantAdmin
// only" and "Reception with approval code" a refund recorded by Reception needs TenantAdmin approval.
public interface IRefundApprovalPolicyReader
{
    Task<bool> CanReceptionRefundWithoutApprovalAsync(Guid tenantId, CancellationToken ct = default);
}
