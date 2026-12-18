using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace Erp.Modules.Core.Services.Legal;

// Kind is "Acceptance" (accept the document) or "Consent" (grant the consent of ConsentType). RequiredFor is "NewActivity"
// or "ConsultationRequest".
public sealed record PendingLegalDocument(
    Guid DocumentId,
    string DocumentType,
    string Audience,
    Guid DocumentVersionId,
    int VersionNumber,
    string TitleAr,
    string TitleEn,
    DateTimeOffset EffectiveAtUtc,
    string Kind,
    string? ConsentType,
    string RequiredFor);

// Computes which required legal versions a user has not accepted (or, for consent texts, has no active consent for), and
// gates new activity on it. The result is cached per user in IDistributedCache; accepting, granting or withdrawing evicts
// the user's entry, and publishing a version rotates a shared epoch that every cache key includes, so all entries expire
// at once on every instance. An entry never outlives the next effective date of an upcoming version.
public sealed class LegalComplianceService : ILegalAcceptanceGate
{
    public const string AcceptanceKind = "Acceptance";
    public const string ConsentKind = "Consent";

    private const string EpochKey = "legal:epoch";
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions CacheJson = new(JsonSerializerDefaults.Web);

    private readonly CoreDbContext _db;
    private readonly IDistributedCache _cache;
    private readonly ICurrentUserService _currentUser;

    public LegalComplianceService(CoreDbContext db, IDistributedCache cache, ICurrentUserService currentUser)
    {
        _db = db;
        _cache = cache;
        _currentUser = currentUser;
    }

    public async Task<LegalGateDenial?> CheckAsync(LegalActivity activity, CancellationToken ct)
    {
        var role = _currentUser.Role;
        if (_currentUser.UserId is not { } userId || LegalRequirements.IsNeverBlocked(role))
            return null;

        var pending = (await GetPendingAsync(userId, role, _currentUser.PatientId, ct))
            .Where(p => p.RequiredFor == nameof(LegalActivity.NewActivity) || (activity == LegalActivity.ConsultationRequest && p.RequiredFor == nameof(LegalActivity.ConsultationRequest)))
            .ToList();
        if (pending.Count == 0)
            return null;

        var versionIds = pending.Select(p => p.DocumentVersionId).ToList();
        return pending.Any(p => p.Kind == AcceptanceKind)
            ? new LegalGateDenial(LegalAcceptanceGateExtensions.AcceptanceRequiredCode, "Accept the current legal documents before starting new activity.", versionIds)
            : new LegalGateDenial(LegalAcceptanceGateExtensions.ConsentRequiredCode, "Grant the required consent before starting new activity.", versionIds);
    }

    public async Task<IReadOnlyList<PendingLegalDocument>> GetPendingAsync(Guid userId, string? role, Guid? patientId, CancellationToken ct)
    {
        if (LegalRequirements.ForRole(role).Count == 0)
            return [];

        var key = await UserKeyAsync(userId, ct);
        var cached = await _cache.GetStringAsync(key, ct);
        if (cached is not null)
            return JsonSerializer.Deserialize<List<PendingLegalDocument>>(cached, CacheJson) ?? [];

        var now = DateTimeOffset.UtcNow;
        var (all, nextChangeUtc) = await ComputePendingAsync([(userId, role)], patientId, now, ct);
        var pending = all[userId];
        var lifetime = nextChangeUtc is { } next && next - now < CacheLifetime ? next - now : CacheLifetime;
        if (lifetime > TimeSpan.Zero)
        {
            await _cache.SetStringAsync(key, JsonSerializer.Serialize(pending, CacheJson),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = lifetime }, ct);
        }

        return pending;
    }

    public async Task EvictUserAsync(Guid userId, CancellationToken ct)
        => await _cache.RemoveAsync(await UserKeyAsync(userId, ct), ct);

    public Task EvictAllAsync(CancellationToken ct)
        => _cache.SetStringAsync(EpochKey, Guid.NewGuid().ToString("N"), ct);

    private async Task<string> UserKeyAsync(Guid userId, CancellationToken ct)
        => $"legal:pending:{await _cache.GetStringAsync(EpochKey, ct) ?? "0"}:{userId:N}";

    // Uncached status of many staff users at once (the TenantAdmin's staff legal status page): one query per table, not
    // one per user.
    public async Task<IReadOnlyDictionary<Guid, List<PendingLegalDocument>>> GetPendingForUsersAsync(
        IReadOnlyList<(Guid UserId, string? Role)> users, CancellationToken ct)
    {
        var (pending, _) = await ComputePendingAsync(users, null, DateTimeOffset.UtcNow, ct);
        return pending;
    }

    // PatientId is used only for a single patient user (consent texts are satisfied by that patient's active grants).
    private async Task<(Dictionary<Guid, List<PendingLegalDocument>> Pending, DateTimeOffset? NextChangeUtc)> ComputePendingAsync(
        IReadOnlyList<(Guid UserId, string? Role)> users, Guid? patientId, DateTimeOffset now, CancellationToken ct)
    {
        var result = users.ToDictionary(u => u.UserId, _ => new List<PendingLegalDocument>());
        var allRequirements = users.SelectMany(u => LegalRequirements.ForRole(u.Role)).Distinct().ToList();
        if (allRequirements.Count == 0)
            return (result, null);

        var types = allRequirements.Select(r => r.DocumentType).Distinct().ToList();
        var audiences = allRequirements.Select(r => r.Audience).Distinct().ToList();

        var documents = (await _db.LegalDocuments.AsNoTracking()
                .Where(d => types.Contains(d.DocumentType) && audiences.Contains(d.Audience))
                .Select(d => new { d.Id, d.DocumentType, d.Audience })
                .ToListAsync(ct))
            .Where(d => allRequirements.Any(r => r.DocumentType == d.DocumentType && r.Audience == d.Audience))
            .ToList();
        var documentIds = documents.Select(d => d.Id).ToList();

        var versions = await _db.LegalDocumentVersions.AsNoTracking()
            .Where(v => documentIds.Contains(v.LegalDocumentId) && v.Status != LegalVersionStatus.Draft)
            .Select(v => new VersionInfo(v.Id, v.LegalDocumentId, v.VersionNumber, v.Status, v.RequiresReacceptance, v.EffectiveAtUtc, v.PublishedAtUtc, v.TitleAr, v.TitleEn))
            .ToListAsync(ct);
        var versionIds = versions.Select(v => v.Id).ToList();
        var userIds = users.Select(u => u.UserId).ToList();

        var accepted = (await _db.LegalAcceptances.AsNoTracking()
                .Where(a => userIds.Contains(a.UserId) && versionIds.Contains(a.DocumentVersionId))
                .Select(a => new { a.UserId, a.DocumentVersionId })
                .ToListAsync(ct))
            .GroupBy(a => a.UserId)
            .ToDictionary(g => g.Key, g => g.Select(a => a.DocumentVersionId).ToHashSet());

        var consentVersions = patientId is { } pid && users.Count == 1
            ? await _db.PatientConsents.AsNoTracking()
                .Where(c => c.PatientId == pid && c.WithdrawnAtUtc == null)
                .Select(c => new { c.ConsentType, c.DocumentVersionId })
                .ToListAsync(ct)
            : [];

        DateTimeOffset? nextChange = null;
        foreach (var (userId, role) in users)
        {
            var userAccepted = accepted.GetValueOrDefault(userId) ?? [];
            foreach (var requirement in LegalRequirements.ForRole(role))
            {
                var document = documents.FirstOrDefault(d => d.DocumentType == requirement.DocumentType && d.Audience == requirement.Audience);
                if (document is null)
                    continue;

                var documentVersions = versions.Where(v => v.LegalDocumentId == document.Id).ToList();
                if (LegalVersionRules.Upcoming(documentVersions, now)?.EffectiveAtUtc is { } upcomingAt && (nextChange is null || upcomingAt < nextChange))
                    nextChange = upcomingAt;

                var inForce = LegalVersionRules.InForce(documentVersions, now);
                if (inForce is null)
                    continue;

                var baseline = LegalVersionRules.BaselineVersionNumber(documentVersions, inForce);
                var counted = documentVersions.Where(v => v.VersionNumber >= baseline).Select(v => v.Id).ToHashSet();
                var satisfied = requirement.Consent is { } consentType
                    ? consentVersions.Any(c => c.ConsentType == consentType && counted.Contains(c.DocumentVersionId))
                    : counted.Overlaps(userAccepted);
                if (satisfied)
                    continue;

                result[userId].Add(new PendingLegalDocument(
                    document.Id,
                    document.DocumentType.ToString(),
                    document.Audience.ToString(),
                    inForce.Id,
                    inForce.VersionNumber,
                    inForce.TitleAr,
                    inForce.TitleEn,
                    inForce.EffectiveAtUtc!.Value,
                    requirement.Consent is null ? AcceptanceKind : ConsentKind,
                    requirement.Consent?.ToString(),
                    requirement.RequiredFor.ToString()));
            }
        }

        return (result, nextChange);
    }
}
