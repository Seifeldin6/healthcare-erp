using Erp.Modules.Inpatient.Data;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Inpatient.Services;

public static class InpatientSequences
{
    // Both counters are upserted inside the caller's transaction; the row stays locked until it ends, so numbers follow
    // commit order and a rolled-back admission or deposit gives its number back.
    public static Task<long> NextAdmissionNumberAsync(InpatientDbContext db, Guid branchId, CancellationToken ct)
        => NextAsync(db, branchId, isReceipt: false, ct);

    public static Task<long> NextDepositReceiptAsync(InpatientDbContext db, Guid branchId, CancellationToken ct)
        => NextAsync(db, branchId, isReceipt: true, ct);

    private static async Task<long> NextAsync(InpatientDbContext db, Guid branchId, bool isReceipt, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Inpatient numbers are issued only inside the transaction that uses them.");

        // Not composed (ToList), because PostgreSQL does not accept an INSERT inside a sub-select.
        var numbers = isReceipt
            ? await db.Database.SqlQuery<long>($"""
                INSERT INTO inpatient.deposit_receipt_counters ("BranchId", "LastNumber") VALUES ({branchId}, 1)
                ON CONFLICT ("BranchId") DO UPDATE SET "LastNumber" = deposit_receipt_counters."LastNumber" + 1
                RETURNING "LastNumber" AS "Value"
                """).ToListAsync(ct)
            : await db.Database.SqlQuery<long>($"""
                INSERT INTO inpatient.admission_counters ("BranchId", "LastNumber") VALUES ({branchId}, 1)
                ON CONFLICT ("BranchId") DO UPDATE SET "LastNumber" = admission_counters."LastNumber" + 1
                RETURNING "LastNumber" AS "Value"
                """).ToListAsync(ct);
        return numbers.Single();
    }
}

// Transaction-scoped advisory locks of the Inpatient module. The second key is a negative constant per purpose, so these
// never collide with the locks of other modules (HospitalBookings uses non-negative keys, Accounting -19xx).
public static class InpatientLocks
{
    private const int AdmissionPurpose = -1701;

    // Serializes the census, the discharge, the cancellation, deposits and refunds of one admission: a census day is
    // never recorded twice, and two refunds can never exceed the deposit balance together.
    public static Task LockAdmissionAsync(InpatientDbContext db, Guid admissionId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({Fold(admissionId)}, {AdmissionPurpose})", ct);

    private const int MedicationOrderPurpose = -1801;

    // Serializes administrations of one medication order, so two devices online can never both record the same dose as
    // given, and PRN interval and 24-hour limits hold under concurrency.
    public static Task LockMedicationOrderAsync(InpatientDbContext db, Guid orderId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({Fold(orderId)}, {MedicationOrderPurpose})", ct);

    private static int Fold(Guid id)
    {
        var bytes = id.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
    }
}
