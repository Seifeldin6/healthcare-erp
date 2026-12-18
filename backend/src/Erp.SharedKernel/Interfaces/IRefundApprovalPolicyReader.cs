namespace Erp.SharedKernel.Interfaces;

// What the tenant's refund approval mode lets Reception do with a refund.
public enum ReceptionRefundRule
{
    TenantAdminOnly,
    Allowed,
    ApprovalCodeRequired
}

// The tenant's refund approval mode as other modules need it. CanReceptionRefundWithoutApprovalAsync is true only in the
// "Reception allowed" mode; in the other modes a refund recorded by Reception at cancellation waits for approval.
public interface IRefundApprovalPolicyReader
{
    Task<bool> CanReceptionRefundWithoutApprovalAsync(Guid tenantId, CancellationToken ct = default);

    Task<ReceptionRefundRule> GetReceptionRefundRuleAsync(Guid tenantId, CancellationToken ct = default);
}
