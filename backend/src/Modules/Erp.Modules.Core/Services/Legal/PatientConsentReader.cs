using Erp.Modules.Core.Data;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace Erp.Modules.Core.Services.Legal;

public sealed class PatientConsentReader : IPatientConsentReader
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(60);

    private readonly CoreDbContext _db;
    private readonly IDistributedCache _cache;

    public PatientConsentReader(CoreDbContext db, IDistributedCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<bool> HasActiveConsentAsync(Guid patientId, ConsentType consentType, CancellationToken ct = default)
    {
        var key = Key(patientId, consentType);
        if (await _cache.GetStringAsync(key, ct) is { } cached)
            return cached == "1";

        var active = await _db.PatientConsents.AsNoTracking()
            .AnyAsync(c => c.PatientId == patientId && c.ConsentType == consentType && c.WithdrawnAtUtc == null, ct);
        await _cache.SetStringAsync(key, active ? "1" : "0",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheLifetime }, ct);
        return active;
    }

    public Task EvictAsync(Guid patientId, ConsentType consentType, CancellationToken ct)
        => _cache.RemoveAsync(Key(patientId, consentType), ct);

    private static string Key(Guid patientId, ConsentType consentType) => $"consent:{patientId:N}:{consentType}";
}
