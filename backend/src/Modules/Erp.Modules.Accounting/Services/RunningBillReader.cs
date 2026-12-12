using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Services;

public sealed class RunningBillReader : IRunningBillReader
{
    private readonly AccountingDbContext _db;

    public RunningBillReader(AccountingDbContext db)
    {
        _db = db;
    }

    // No invoice settles on-account charges yet, so every active on-account charge is still owed.
    public async Task<decimal> GetUnpaidOnAccountTotalAsync(Guid tenantId, string encounterType, Guid encounterId, CancellationToken ct)
        => await _db.ChargeItems.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.EncounterType == encounterType && c.EncounterId == encounterId &&
                        c.Status == ChargeItemStatus.Active && c.SettlementStatus == ChargeSettlementStatuses.OnAccount)
            .SumAsync(c => (decimal?)c.Amount, ct) ?? 0m;
}
