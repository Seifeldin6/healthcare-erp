using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.Payouts;

// Member-initialized (not positional) so queries can keep filtering and sorting on the projected sums in SQL.
public sealed record ConsultantBalance
{
    public Guid ConsultantUserId { get; init; }
    public decimal PendingAmount { get; init; }
    public decimal AvailableAmount { get; init; }
}

// Writes and reads the consultant ledger. Every write happens inside the caller's transaction together with the money
// change it mirrors (payment paid, refund completed, payout claimed or returned); balances are sums in SQL.
public static class ConsultantLedger
{
    // Payments whose earnings may become available; RefundPending, Refunding and RequiresManualReview never release.
    private static readonly PaymentStatus[] ReleasableStatuses = [PaymentStatus.Paid, PaymentStatus.Completed, PaymentStatus.Refunded];

    public static async Task<decimal?> CurrentCommissionPercentAsync(CoreDbContext db, Guid consultantUserId, DateTimeOffset at, CancellationToken ct)
        => await db.ConsultantCommissionRates.AsNoTracking()
            .Where(r => r.ConsultantUserId == consultantUserId && r.EffectiveFromUtc <= at && !r.IsDeleted)
            .OrderByDescending(r => r.EffectiveFromUtc)
            .Select(r => (decimal?)r.Percent)
            .FirstOrDefaultAsync(ct);

    // Called with the payment that just became Paid, before the same SaveChanges.
    public static void RecordEarning(CoreDbContext db, Payment payment, Guid consultantUserId, decimal commissionPercent, DateTimeOffset now)
    {
        var commission = ConsultantCommissionRate.CommissionOf(payment.Amount, commissionPercent);
        db.ConsultantLedgerEntries.Add(ConsultantLedgerEntry.ForPayment(
            consultantUserId, LedgerEntryType.Earning, payment.Amount, commissionPercent, payment.Id, payment.ReferenceEntityId,
            LedgerEntryState.Pending, null, now));
        db.ConsultantLedgerEntries.Add(ConsultantLedgerEntry.ForPayment(
            consultantUserId, LedgerEntryType.Commission, -commission, commissionPercent, payment.Id, payment.ReferenceEntityId,
            LedgerEntryState.Pending, null, now));
    }

    // A completed refund reverses the earning and the commission. The reversal follows the earning's state: still pending
    // (nothing was payable yet) or available, where it may make the balance negative after a payout; the next payout nets it.
    public static async Task RecordRefundAsync(CoreDbContext db, Guid paymentId, DateTimeOffset now, CancellationToken ct)
    {
        var entries = await db.ConsultantLedgerEntries.AsNoTracking()
            .Where(e => e.PaymentId == paymentId)
            .ToListAsync(ct);

        var earning = entries.FirstOrDefault(e => e.EntryType == LedgerEntryType.Earning);
        if (earning is null || entries.Any(e => e.EntryType == LedgerEntryType.RefundReversal))
            return;

        var commission = entries.FirstOrDefault(e => e.EntryType == LedgerEntryType.Commission);
        db.ConsultantLedgerEntries.Add(ConsultantLedgerEntry.ForPayment(
            earning.ConsultantUserId, LedgerEntryType.RefundReversal, -earning.Amount, earning.CommissionPercent, paymentId,
            earning.ConsultationId!.Value, earning.State, earning.AvailableAtUtc, now));
        if (commission is not null && commission.Amount != 0m)
        {
            db.ConsultantLedgerEntries.Add(ConsultantLedgerEntry.ForPayment(
                earning.ConsultantUserId, LedgerEntryType.CommissionReversal, -commission.Amount, commission.CommissionPercent, paymentId,
                earning.ConsultationId!.Value, earning.State, earning.AvailableAtUtc, now));
        }
    }

    // The consultation reached a final state (completed, or cancelled without a refund): its pending entries become
    // payable at availableAtUtc. A later final event never moves an already scheduled release.
    public static Task<int> ScheduleReleaseAsync(CoreDbContext db, Guid paymentId, DateTimeOffset availableAtUtc, DateTimeOffset now, CancellationToken ct)
        => db.ConsultantLedgerEntries
            .Where(e => e.PaymentId == paymentId && e.State == LedgerEntryState.Pending && e.AvailableAtUtc == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.AvailableAtUtc, availableAtUtc)
                .SetProperty(e => e.UpdatedAt, now), ct);

    public static Task<int> ReleaseDueAsync(CoreDbContext db, DateTimeOffset now, CancellationToken ct)
        => db.ConsultantLedgerEntries
            .Where(e => e.State == LedgerEntryState.Pending &&
                        e.AvailableAtUtc <= now &&
                        db.Payments.Any(p => p.Id == e.PaymentId && ReleasableStatuses.Contains(p.Status)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.State, LedgerEntryState.Available)
                .SetProperty(e => e.UpdatedAt, now), ct);

    public static IQueryable<ConsultantBalance> Balances(CoreDbContext db)
        => db.ConsultantLedgerEntries.AsNoTracking()
            .GroupBy(e => e.ConsultantUserId)
            .Select(g => new ConsultantBalance
            {
                ConsultantUserId = g.Key,
                PendingAmount = g.Sum(e => e.State == LedgerEntryState.Pending ? e.Amount : 0m),
                AvailableAmount = g.Sum(e => e.State == LedgerEntryState.Available ? e.Amount : 0m)
            });

    public static async Task<ConsultantBalance> BalanceAsync(CoreDbContext db, Guid consultantUserId, CancellationToken ct)
        => await db.ConsultantLedgerEntries.AsNoTracking()
               .Where(e => e.ConsultantUserId == consultantUserId)
               .GroupBy(e => e.ConsultantUserId)
               .Select(g => new ConsultantBalance
               {
                   ConsultantUserId = g.Key,
                   PendingAmount = g.Sum(e => e.State == LedgerEntryState.Pending ? e.Amount : 0m),
                   AvailableAmount = g.Sum(e => e.State == LedgerEntryState.Available ? e.Amount : 0m)
               })
               .FirstOrDefaultAsync(ct)
           ?? new ConsultantBalance { ConsultantUserId = consultantUserId };
}
