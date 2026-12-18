using Erp.SharedKernel.Entities;

namespace Erp.Modules.Accounting.Entities;

// An insurer, company or government body with its own price list. Structure only: coverage, pre-approvals and claims
// belong to the future Accounting insurance work.
public class Payer : BaseEntity
{
    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public PayerType PayerType { get; private set; }
    public bool IsActive { get; private set; } = true;

    private Payer() { }

    public static Payer Create(Guid? id, Guid tenantId, string name, PayerType payerType, Guid createdByUserId)
    {
        var payer = new Payer
        {
            TenantId = tenantId,
            Name = name.Trim(),
            PayerType = payerType,
            IsActive = true,
            CreatedBy = createdByUserId.ToString()
        };
        if (id is { } clientId)
            payer.Id = clientId;
        return payer;
    }

    public void Update(string name, PayerType payerType, bool isActive, Guid byUserId, DateTimeOffset now)
    {
        Name = name.Trim();
        PayerType = payerType;
        IsActive = isActive;
        UpdatedBy = byUserId.ToString();
        UpdatedAt = now;
    }
}
