using Erp.Modules.Accounting.Data;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Services;

// Transaction-scoped advisory locks of the Accounting module. The second key is a negative constant per purpose, so these
// never collide with the (doctor, day number) locks of HospitalBookings, whose second key is never negative.
public static class AccountingLocks
{
    private const int ChargeItemPurpose = -1901;
    private const int PriceListDefaultPurpose = -1902;

    // Serializes the item and its void, so a void that arrives while the item is being stored is never lost.
    public static Task LockChargeItemAsync(AccountingDbContext db, Guid chargeItemId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({Fold(chargeItemId)}, {ChargeItemPurpose})", ct);

    // Serializes default-flag changes of one tenant's price lists (create as default, make default).
    public static Task LockTenantPriceListsAsync(AccountingDbContext db, Guid tenantId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({Fold(tenantId)}, {PriceListDefaultPurpose})", ct);

    private static int Fold(Guid id)
    {
        var bytes = id.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
    }
}
