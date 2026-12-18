using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.Legal;

public sealed record AcceptanceContext(AcceptanceChannel Channel, string Locale, string? ClientInfo, string? IpAddress);

// Writes acceptances and consent grants. Every version id is checked first (it must belong to a document of the caller's
// audience and be the version in force or the upcoming one), so a refused request changes nothing.
public sealed class LegalRecordService
{
    public const string DocumentNotFoundCode = "LEGAL_DOCUMENT_NOT_FOUND";
    public const string VersionOutdatedCode = "LEGAL_VERSION_OUTDATED";

    private readonly CoreDbContext _db;
    private readonly LegalComplianceService _compliance;
    private readonly PatientConsentReader _consentReader;

    public LegalRecordService(CoreDbContext db, LegalComplianceService compliance, PatientConsentReader consentReader)
    {
        _db = db;
        _compliance = compliance;
        _consentReader = consentReader;
    }

    public sealed record ResolvedVersion(Guid VersionId, LegalDocumentType DocumentType, LegalAudience Audience, int VersionNumber);

    // Accepts the versions for the user. For a patient, accepting a consent text also grants that consent (in the same
    // transaction as the acceptance), because both mean the patient agreed to it.
    public async Task<IReadOnlyList<LegalAcceptance>> AcceptAsync(
        Guid userId,
        string role,
        Guid? patientId,
        IReadOnlyCollection<Guid> versionIds,
        AcceptanceContext context,
        CancellationToken ct)
    {
        var resolved = await ResolveAsync(versionIds, LegalRequirements.AudiencesForRole(role), ct);
        var now = DateTimeOffset.UtcNow;

        var existing = await _db.LegalAcceptances
            .Where(a => a.UserId == userId && versionIds.Contains(a.DocumentVersionId))
            .ToListAsync(ct);

        var results = new List<LegalAcceptance>();
        foreach (var version in resolved)
        {
            var acceptance = existing.FirstOrDefault(a => a.DocumentVersionId == version.VersionId);
            if (acceptance is null)
            {
                acceptance = LegalAcceptance.Create(userId, version.VersionId, context.Channel, context.Locale, context.ClientInfo, context.IpAddress, now);
                _db.LegalAcceptances.Add(acceptance);
            }

            results.Add(acceptance);
        }

        var consents = role == Roles.Patient && patientId is { } pid
            ? resolved.Where(v => LegalRequirements.ConsentFor(v.DocumentType) is not null).ToList()
            : [];

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        await _db.SaveChangesAsync(ct);
        foreach (var version in consents)
            await GrantInTransactionAsync(patientId!.Value, LegalRequirements.ConsentFor(version.DocumentType)!.Value, version.VersionId, userId, null, ct);
        await tx.CommitAsync(ct);

        await _compliance.EvictUserAsync(userId, ct);
        foreach (var version in consents)
            await _consentReader.EvictAsync(patientId!.Value, LegalRequirements.ConsentFor(version.DocumentType)!.Value, ct);

        return results;
    }

    // The patient grants a consent from the app. The matching acceptance of the consent text is recorded with it.
    public async Task<PatientConsent> GrantByPatientAsync(
        Guid userId,
        Guid patientId,
        ConsentType consentType,
        Guid versionId,
        AcceptanceContext context,
        CancellationToken ct)
    {
        await ResolveConsentVersionAsync(consentType, versionId, ct);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        if (!await _db.LegalAcceptances.AnyAsync(a => a.UserId == userId && a.DocumentVersionId == versionId, ct))
        {
            _db.LegalAcceptances.Add(LegalAcceptance.Create(userId, versionId, context.Channel, context.Locale, context.ClientInfo, context.IpAddress, DateTimeOffset.UtcNow));
            await _db.SaveChangesAsync(ct);
        }

        var consent = await GrantInTransactionAsync(patientId, consentType, versionId, userId, null, ct);
        await tx.CommitAsync(ct);

        await _compliance.EvictUserAsync(userId, ct);
        await _consentReader.EvictAsync(patientId, consentType, ct);
        return consent;
    }

    // Front desk staff record a consent the patient signed on paper. Health-data processing and history sharing only.
    public async Task<PatientConsent> RecordSignedByStaffAsync(
        Guid? clientId,
        Guid patientId,
        Guid patientUserId,
        ConsentType consentType,
        Guid versionId,
        Guid staffUserId,
        Guid staffTenantId,
        Guid? signedFormFileId,
        string? paperReference,
        CancellationToken ct)
    {
        await ResolveConsentVersionAsync(consentType, versionId, ct);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var consent = await GrantInTransactionAsync(patientId, consentType, versionId, staffUserId,
            (clientId, staffTenantId, signedFormFileId, paperReference), ct);
        await tx.CommitAsync(ct);

        await _compliance.EvictUserAsync(patientUserId, ct);
        await _consentReader.EvictAsync(patientId, consentType, ct);
        return consent;
    }

    // Desk registration checks every consent text before creating the patient, then records the signed consents in the
    // registration's own transaction (the caller opens it and evicts the caches after commit).
    public Task ValidateConsentVersionAsync(ConsentType consentType, Guid versionId, CancellationToken ct)
        => ResolveConsentVersionAsync(consentType, versionId, ct);

    public Task<PatientConsent> RecordSignedInCurrentTransactionAsync(
        Guid? clientId,
        Guid patientId,
        ConsentType consentType,
        Guid versionId,
        Guid staffUserId,
        Guid staffTenantId,
        Guid? signedFormFileId,
        string? paperReference,
        CancellationToken ct)
    {
        if (_db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Recording a consent at registration needs an open transaction.");

        return GrantInTransactionAsync(patientId, consentType, versionId, staffUserId, (clientId, staffTenantId, signedFormFileId, paperReference), ct);
    }

    // A guardian accepts a consent in the app for a new child record, inside the registration's transaction. The guardian's
    // acceptance of the consent text is recorded on the guardian's account as well.
    public async Task<PatientConsent> RecordByGuardianInCurrentTransactionAsync(
        Guid dependentPatientId,
        ConsentType consentType,
        Guid versionId,
        Guid guardianUserId,
        AcceptanceContext context,
        CancellationToken ct)
    {
        if (_db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Recording a guardian consent needs an open transaction.");

        if (!await _db.LegalAcceptances.AnyAsync(a => a.UserId == guardianUserId && a.DocumentVersionId == versionId, ct))
            _db.LegalAcceptances.Add(LegalAcceptance.Create(guardianUserId, versionId, context.Channel, context.Locale, context.ClientInfo, context.IpAddress, DateTimeOffset.UtcNow));

        var consent = PatientConsent.GrantByGuardian(dependentPatientId, consentType, versionId, guardianUserId, DateTimeOffset.UtcNow);
        _db.PatientConsents.Add(consent);
        _db.AuditLogs.Add(AuditLog.Create(
            guardianUserId,
            null,
            ModuleNames.Core,
            nameof(PatientConsent),
            consent.Id.ToString(),
            AuditActionType.GrantConsent,
            null,
            JsonSerializer.Serialize(new
            {
                consent.PatientId,
                ConsentType = consentType.ToString(),
                consent.DocumentVersionId,
                Method = consent.Method.ToString()
            })));
        await _db.SaveChangesAsync(ct);
        return consent;
    }

    public async Task EvictAfterCommitAsync(Guid patientUserId, Guid patientId, IEnumerable<ConsentType> consentTypes, CancellationToken ct)
    {
        await _compliance.EvictUserAsync(patientUserId, ct);
        foreach (var consentType in consentTypes.Distinct())
            await _consentReader.EvictAsync(patientId, consentType, ct);
    }

    public async Task<PatientConsent> WithdrawAsync(Guid userId, Guid patientId, ConsentType consentType, CancellationToken ct)
    {
        var consent = await _db.PatientConsents
            .FirstOrDefaultAsync(c => c.PatientId == patientId && c.ConsentType == consentType && c.WithdrawnAtUtc == null, ct)
            ?? throw new DomainException("CONSENT_NOT_FOUND", "There is no active consent of this type.", 404);

        consent.Withdraw(userId, ConsentMethod.PatientApp, DateTimeOffset.UtcNow);
        _db.AuditLogs.Add(AuditLog.Create(
            userId,
            null,
            ModuleNames.Core,
            nameof(PatientConsent),
            consent.Id.ToString(),
            AuditActionType.WithdrawConsent,
            JsonSerializer.Serialize(new { ConsentType = consentType.ToString(), Active = true }),
            JsonSerializer.Serialize(new { ConsentType = consentType.ToString(), Active = false, consent.WithdrawnAtUtc })));
        await _db.SaveChangesAsync(ct);

        await _compliance.EvictUserAsync(userId, ct);
        await _consentReader.EvictAsync(patientId, consentType, ct);
        return consent;
    }

    public async Task<IReadOnlyList<ResolvedVersion>> ResolveAsync(
        IReadOnlyCollection<Guid> versionIds,
        IReadOnlyList<LegalAudience> allowedAudiences,
        CancellationToken ct)
    {
        var rows = await _db.LegalDocumentVersions.AsNoTracking()
            .Where(v => versionIds.Contains(v.Id) && v.Status != LegalVersionStatus.Draft)
            .Join(_db.LegalDocuments.AsNoTracking(), v => v.LegalDocumentId, d => d.Id, (v, d) => new { v.Id, v.LegalDocumentId, d.DocumentType, d.Audience, v.VersionNumber })
            .ToListAsync(ct);

        if (rows.Count != versionIds.Distinct().Count() ||
            rows.Any(r => r.Audience == LegalAudience.Website || !allowedAudiences.Contains(r.Audience)))
            throw new DomainException(DocumentNotFoundCode, "One or more legal document versions could not be found for this account.", 404);

        var documentIds = rows.Select(r => r.LegalDocumentId).Distinct().ToList();
        var versions = await LoadVersionInfosAsync(documentIds, ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var row in rows)
        {
            if (!LegalVersionRules.IsAcceptable(versions.Where(v => v.LegalDocumentId == row.LegalDocumentId).ToList(), row.Id, now))
                throw new DomainException(VersionOutdatedCode, "A legal document version is no longer current. Reload the documents and accept the current version.");
        }

        return rows.Select(r => new ResolvedVersion(r.Id, r.DocumentType, r.Audience, r.VersionNumber)).ToList();
    }

    public Task<List<VersionInfo>> LoadVersionInfosAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct)
        => _db.LegalDocumentVersions.AsNoTracking()
            .Where(v => documentIds.Contains(v.LegalDocumentId) && v.Status != LegalVersionStatus.Draft)
            .Select(v => new VersionInfo(v.Id, v.LegalDocumentId, v.VersionNumber, v.Status, v.RequiresReacceptance, v.EffectiveAtUtc, v.PublishedAtUtc, v.TitleAr, v.TitleEn))
            .ToListAsync(ct);

    private async Task ResolveConsentVersionAsync(ConsentType consentType, Guid versionId, CancellationToken ct)
    {
        var resolved = await ResolveAsync([versionId], [LegalAudience.Patient], ct);
        if (resolved[0].DocumentType != LegalRequirements.DocumentFor(consentType))
            throw new DomainException(DocumentNotFoundCode, "The document version is not the consent text of this consent type.", 404);
    }

    // An active grant for the same version is returned as it is; a grant for an older version is closed and replaced, so
    // the partial unique index (one active grant per patient and type) always holds.
    private async Task<PatientConsent> GrantInTransactionAsync(
        Guid patientId,
        ConsentType consentType,
        Guid versionId,
        Guid actorUserId,
        (Guid? ClientId, Guid TenantId, Guid? SignedFormFileId, string? PaperReference)? staff,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var active = await _db.PatientConsents
            .FirstOrDefaultAsync(c => c.PatientId == patientId && c.ConsentType == consentType && c.WithdrawnAtUtc == null, ct);

        if (active is not null && active.DocumentVersionId == versionId && staff is null)
            return active;

        if (staff?.ClientId is { } clientId && await _db.PatientConsents.AnyAsync(c => c.Id == clientId, ct))
            throw new DomainException("DUPLICATE_RESOURCE", "A consent with this id already exists.");

        if (active is not null)
        {
            active.Withdraw(actorUserId, staff is null ? ConsentMethod.PatientApp : ConsentMethod.StaffRecordedSigned, now);
            await _db.SaveChangesAsync(ct);
        }

        var consent = staff is { } s
            ? PatientConsent.RecordSignedByStaff(s.ClientId, patientId, consentType, versionId, actorUserId, s.TenantId, s.SignedFormFileId, s.PaperReference, now)
            : PatientConsent.GrantByPatient(patientId, consentType, versionId, now);
        _db.PatientConsents.Add(consent);
        _db.AuditLogs.Add(AuditLog.Create(
            actorUserId,
            staff?.TenantId,
            ModuleNames.Core,
            nameof(PatientConsent),
            consent.Id.ToString(),
            AuditActionType.GrantConsent,
            active is null ? null : JsonSerializer.Serialize(new { ReplacedConsentId = active.Id, active.DocumentVersionId }),
            JsonSerializer.Serialize(new
            {
                consent.PatientId,
                ConsentType = consentType.ToString(),
                consent.DocumentVersionId,
                Method = consent.Method.ToString(),
                consent.SignedFormFileId,
                consent.PaperReference
            })));
        await _db.SaveChangesAsync(ct);
        return consent;
    }
}
