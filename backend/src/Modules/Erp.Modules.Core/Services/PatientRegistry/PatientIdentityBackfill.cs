using Erp.Modules.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Core.Services.PatientRegistry;

// One-time move of plaintext national IDs (rows written before task 15b) to ciphertext plus lookup hash. It runs at every
// startup once the schema is migrated and does nothing when no plaintext is left, so it is safe to re-run and resumes
// after an interruption. Each batch runs in its own transaction under an advisory lock, so several API instances starting
// together never process the same rows twice.
public sealed class PatientIdentityBackfill
{
    private const int BatchSize = 500;

    // pg_advisory_xact_lock key of this job ("PIDB" in ASCII).
    private const long LockKey = 0x50494442;

    private readonly CoreDbContext _db;
    private readonly PatientIdentityProtector _identity;
    private readonly ILogger<PatientIdentityBackfill> _logger;

    public PatientIdentityBackfill(CoreDbContext db, PatientIdentityProtector identity, ILogger<PatientIdentityBackfill> logger)
    {
        _db = db;
        _identity = identity;
        _logger = logger;
    }

    public async Task<int> RunAsync(CancellationToken ct)
    {
        var converted = 0;
        var withoutHash = 0;
        while (true)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockKey})", ct);

            var batch = await _db.Patients.IgnoreQueryFilters()
                .Where(p => p.LegacyNationalId != null)
                .OrderBy(p => p.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0)
                break;

            var normalized = batch.ToDictionary(p => p.Id, p => PatientIdentityProtector.Normalize(p.LegacyNationalId));
            var hashes = batch
                .Where(p => normalized[p.Id].Length > 0)
                .ToDictionary(p => p.Id, p => _identity.NationalIdHash(normalized[p.Id]));
            var candidates = hashes.Values.ToList();
            var taken = (await _db.Patients.IgnoreQueryFilters().AsNoTracking()
                    .Where(p => p.NationalIdHash != null && candidates.Contains(p.NationalIdHash))
                    .Select(p => p.NationalIdHash!)
                    .ToListAsync(ct))
                .Select(Convert.ToHexString)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var patient in batch)
            {
                if (!hashes.TryGetValue(patient.Id, out var hash))
                {
                    patient.ReplaceLegacyNationalId(null, keepLookupHash: false);
                    continue;
                }

                var unique = taken.Add(Convert.ToHexString(hash));
                if (!unique)
                    withoutHash++;
                patient.ReplaceLegacyNationalId(_identity.ProtectNationalId(normalized[patient.Id]), keepLookupHash: unique);
                converted++;
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        if (converted > 0)
            _logger.LogInformation("Encrypted {Count} plaintext national IDs at rest.", converted);
        if (withoutHash > 0)
            _logger.LogWarning("{Count} national IDs repeat another patient's number after normalization; they are encrypted without a lookup hash and need a duplicate review.", withoutHash);
        return converted;
    }
}
