namespace Erp.SharedKernel.Interfaces;

// The reception cash drawer lives in HospitalBookings. Other modules that take money at the desk (Inpatient deposits)
// attach their rows to the cashier's open shift and report their own totals when the drawer is read or closed.
public interface ICashDrawerDirectory
{
    // The cashier's open shift at the branch, if any.
    Task<Guid?> GetOpenShiftIdAsync(Guid cashierUserId, Guid branchId, CancellationToken ct = default);
}

public sealed record CashDrawerSourceLine(string PaymentMethod, int Count, decimal Amount);

// Collections and refunds of one source for one shift, grouped by method in the database. Lines whose method is "Cash"
// count towards the expected cash in the drawer.
public sealed record CashDrawerSourceTotals(
    string Source,
    IReadOnlyList<CashDrawerSourceLine> Collections,
    IReadOnlyList<CashDrawerSourceLine> Refunds)
{
    public const string CashMethod = "Cash";
}

// Implemented by each module whose desk payments join the drawer (not by HospitalBookings, which owns it).
public interface ICashDrawerCollectionSource
{
    Task<CashDrawerSourceTotals> GetTotalsAsync(Guid shiftId, CancellationToken ct = default);
}
