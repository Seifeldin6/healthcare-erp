using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Enums;

namespace Erp.Modules.Core.Entities;

public class Tenant : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public TenantType TenantType { get; private set; }
    public SubscriptionPlan SubscriptionPlan { get; private set; }
    public SubscriptionStatus SubscriptionStatus { get; private set; } = SubscriptionStatus.Pending;
    public string EnabledModulesJson { get; private set; } = "[]";
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset? SubscriptionExpiresAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; } = DateTime.UtcNow;

    private Tenant() { }

    public static Tenant Create(
        string name,
        TenantType tenantType,
        SubscriptionPlan subscriptionPlan,
        string enabledModulesJson,
        DateTimeOffset? subscriptionExpiresAtUtc,
        SubscriptionStatus subscriptionStatus = SubscriptionStatus.Pending)
    {
        return new Tenant
        {
            Name = name,
            TenantType = tenantType,
            SubscriptionPlan = subscriptionPlan,
            SubscriptionStatus = subscriptionStatus,
            EnabledModulesJson = enabledModulesJson,
            SubscriptionExpiresAtUtc = subscriptionExpiresAtUtc
        };
    }

    public static Tenant Create(
        Guid id,
        string name,
        TenantType tenantType,
        SubscriptionPlan subscriptionPlan,
        string enabledModulesJson,
        DateTimeOffset? subscriptionExpiresAtUtc,
        SubscriptionStatus subscriptionStatus = SubscriptionStatus.Pending)
    {
        var tenant = Create(
            name,
            tenantType,
            subscriptionPlan,
            enabledModulesJson,
            subscriptionExpiresAtUtc,
            subscriptionStatus);
        tenant.Id = id;
        return tenant;
    }

    public void UpdateSubscription(
        SubscriptionStatus status,
        SubscriptionPlan? plan,
        DateTimeOffset? expiresAtUtc)
    {
        SubscriptionStatus = status;
        if (plan.HasValue)
            SubscriptionPlan = plan.Value;
        SubscriptionExpiresAtUtc = expiresAtUtc;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
