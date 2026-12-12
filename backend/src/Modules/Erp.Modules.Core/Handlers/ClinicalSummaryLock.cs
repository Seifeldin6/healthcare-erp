using Erp.Modules.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

// Serializes every read-modify-write of one patient's clinical summary (visit and prescription handlers, the patient's own
// edit) inside the caller's transaction. It covers a summary that does not exist yet, which a row lock cannot; the xmin
// row version still turns any writer that skips this lock into a concurrency conflict instead of a lost entry.
public static class ClinicalSummaryLock
{
    private const int LockNamespace = 0x434C4E53;

    public static Task AcquireAsync(CoreDbContext db, Guid patientId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockNamespace}, {Fold(patientId)})", ct);

    private static int Fold(Guid id)
    {
        var bytes = id.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
    }
}
