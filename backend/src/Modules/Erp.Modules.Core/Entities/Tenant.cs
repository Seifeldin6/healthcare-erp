using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Enums;

namespace Erp.Modules.Core.Entities;

// The tenant's plan and modules live in its TenantSubscription.
public class Tenant : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public TenantType TenantType { get; private set; }
    public bool IsActive { get; private set; } = true;
    public RefundApprovalMode RefundApprovalMode { get; private set; } = RefundApprovalMode.AdminOnly;
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private Tenant() { }

    public static Tenant Create(string name, TenantType tenantType)
        => new() { Name = name, TenantType = tenantType };

    public static Tenant Create(Guid id, string name, TenantType tenantType)
    {
        var tenant = Create(name, tenantType);
        tenant.Id = id;
        return tenant;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetRefundApprovalMode(RefundApprovalMode mode)
    {
        RefundApprovalMode = mode;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
