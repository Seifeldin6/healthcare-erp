using Erp.Modules.Inpatient.Data;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Inpatient.Services;

// Deposits and deposit refunds the cashier took during a shift, summed per method in the database, for the reception
// drawer's running report and its closing totals (HospitalBookings).
public sealed class InpatientCashDrawerSource : ICashDrawerCollectionSource
{
    public const string SourceName = "InpatientDeposits";

    private readonly InpatientDbContext _db;

    public InpatientCashDrawerSource(InpatientDbContext db)
    {
        _db = db;
    }

    public async Task<CashDrawerSourceTotals> GetTotalsAsync(Guid shiftId, CancellationToken ct = default)
    {
        var deposits = await _db.Deposits.AsNoTracking().Where(d => d.CashDrawerShiftId == shiftId)
            .GroupBy(d => d.Method)
            .Select(g => new { Method = g.Key, Count = g.Count(), Amount = g.Sum(d => d.Amount) })
            .ToListAsync(ct);
        var refunds = await _db.DepositRefunds.AsNoTracking().Where(r => r.CashDrawerShiftId == shiftId)
            .GroupBy(r => r.Method)
            .Select(g => new { Method = g.Key, Count = g.Count(), Amount = g.Sum(r => r.Amount) })
            .ToListAsync(ct);

        return new CashDrawerSourceTotals(
            SourceName,
            deposits.OrderBy(d => d.Method).Select(d => new CashDrawerSourceLine(d.Method.ToString(), d.Count, d.Amount)).ToList(),
            refunds.OrderBy(r => r.Method).Select(r => new CashDrawerSourceLine(r.Method.ToString(), r.Count, r.Amount)).ToList());
    }
}
