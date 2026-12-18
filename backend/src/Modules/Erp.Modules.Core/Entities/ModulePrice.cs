using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

// Price history of a sellable module per billing period, in the platform currency. A change closes the current row and
// opens a new one; rows are never edited in place.
public class ModulePrice : BaseEntity
{
    public string ModuleName { get; private set; } = default!;
    public BillingPeriod BillingPeriod { get; private set; }
    public decimal Amount { get; private set; }
    public DateTimeOffset EffectiveFromUtc { get; private set; }
    public DateTimeOffset? EffectiveToUtc { get; private set; }
    public Guid SetByUserId { get; private set; }

    private ModulePrice() { }

    public static ModulePrice Create(string moduleName, BillingPeriod period, decimal amount, Guid setByUserId, DateTimeOffset now)
        => new()
        {
            ModuleName = moduleName,
            BillingPeriod = period,
            Amount = decimal.Round(amount, 2),
            EffectiveFromUtc = now,
            SetByUserId = setByUserId,
            CreatedAt = now,
            UpdatedAt = now
        };

    public void Close(DateTimeOffset now)
    {
        EffectiveToUtc = now;
        UpdatedAt = now;
    }
}
