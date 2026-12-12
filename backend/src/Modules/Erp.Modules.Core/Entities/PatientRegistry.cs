using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

// A patient's file at one tenant. Patients are platform-wide (one PatientId); each tenant numbers its own files from a
// per-tenant counter, so the number is gapless and unique inside the tenant. A file is opened at desk registration or by
// the first service the tenant renders to the patient.
public class PatientFileNumber : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid PatientId { get; private set; }
    public long Number { get; private set; }
    public Guid? OpenedByUserId { get; private set; }
    public DateTimeOffset OpenedAtUtc { get; private set; }

    private PatientFileNumber() { }

    public static PatientFileNumber Open(Guid tenantId, Guid patientId, long number, Guid? openedByUserId, DateTimeOffset now)
        => new()
        {
            TenantId = tenantId,
            PatientId = patientId,
            Number = number,
            OpenedByUserId = openedByUserId,
            OpenedAtUtc = now
        };
}

// The patient's approval that one tenant's clinicians may see records from other tenants (owner decision M-02). Without
// it a booking at the tenant shows only the tenant's own records, even with history-sharing consent. Granted and revoked
// by the patient (or a guardian) in the app; rows are never deleted, a revocation closes the row and a new grant opens a
// new one. Source Grandfathered marked tenants where the patient already had a file before the rule was built; those rows
// were retired (owner decision P-02), and only online bookings (SelfBooked) and app approvals (App) grant access.
public class PatientTenantHistoryApproval : BaseEntity
{
    public const string SourceApp = "App";
    public const string SourceGrandfathered = "Grandfathered";
    public const string SourceSelfBooked = "SelfBooked";

    public Guid PatientId { get; private set; }
    public Guid TenantId { get; private set; }
    public string Source { get; private set; } = SourceApp;
    public DateTimeOffset GrantedAtUtc { get; private set; }
    public Guid? GrantedByUserId { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public Guid? RevokedByUserId { get; private set; }

    public bool IsActive => RevokedAtUtc is null;

    private PatientTenantHistoryApproval() { }

    public static PatientTenantHistoryApproval GrantInApp(Guid patientId, Guid tenantId, Guid byUserId, DateTimeOffset now)
        => new()
        {
            PatientId = patientId,
            TenantId = tenantId,
            Source = SourceApp,
            GrantedAtUtc = now,
            GrantedByUserId = byUserId
        };

    // An online booking the patient (or a guardian) made and that was confirmed: the patient's own act in the app.
    public static PatientTenantHistoryApproval GrantBySelfBooking(Guid patientId, Guid tenantId, Guid? byUserId, DateTimeOffset now)
        => new()
        {
            PatientId = patientId,
            TenantId = tenantId,
            Source = SourceSelfBooked,
            GrantedAtUtc = now,
            GrantedByUserId = byUserId
        };

    public void Revoke(Guid byUserId, DateTimeOffset now)
    {
        if (RevokedAtUtc is not null)
            return;
        RevokedAtUtc = now;
        RevokedByUserId = byUserId;
        UpdatedAt = now;
    }

    // Closed by the platform, not by the patient: RevokedByUserId stays empty, which is how a backfill tells a retired
    // Grandfathered row from the patient's own revocation (the latter is never re-approved by a backfill).
    public void RevokeBySystem(DateTimeOffset now)
    {
        if (RevokedAtUtc is not null)
            return;
        RevokedAtUtc = now;
        UpdatedAt = now;
    }
}

// Last file number issued per tenant; incremented by an atomic upsert inside the transaction that opens the file.
public class PatientFileCounter
{
    public Guid TenantId { get; private set; }
    public long LastNumber { get; private set; }

    private PatientFileCounter() { }
}

// A merge of a desk-registered duplicate (source) into a patient of the same tenant (target). Nothing is deleted: the
// source keeps its row, consents and file number and points at the target; the modules re-point the source's records at
// this tenant and record each moved row, so an undo restores exactly the previous state.
public class PatientMerge : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid SourcePatientId { get; private set; }
    public Guid TargetPatientId { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid MergedByUserId { get; private set; }
    public DateTimeOffset MergedAtUtc { get; private set; }
    public Guid? UndoneByUserId { get; private set; }
    public DateTimeOffset? UndoneAtUtc { get; private set; }
    public string? UndoReason { get; private set; }

    private PatientMerge() { }

    public bool IsActive => UndoneAtUtc is null;

    public static PatientMerge Create(Guid tenantId, Guid sourcePatientId, Guid targetPatientId, string reason, Guid mergedByUserId, DateTimeOffset now)
    {
        if (sourcePatientId == targetPatientId)
            throw new DomainException("VALIDATION_ERROR", "A patient cannot be merged into itself.", 400);

        return new PatientMerge
        {
            TenantId = tenantId,
            SourcePatientId = sourcePatientId,
            TargetPatientId = targetPatientId,
            Reason = reason,
            MergedByUserId = mergedByUserId,
            MergedAtUtc = now
        };
    }

    public void Undo(Guid byUserId, string reason, DateTimeOffset now)
    {
        if (!IsActive)
            throw new DomainException("PATIENT_MERGE_NOT_FOUND", "The merge was already undone.", 404);

        UndoneByUserId = byUserId;
        UndoneAtUtc = now;
        UndoReason = reason;
        UpdatedAt = now;
    }
}

// A family link: the guardian's own account books for the dependent (a child, who needs no national ID of its own) and
// reads the dependent's bookings and visits. Front desk staff link a dependent after checking the papers (birth
// certificate or guardianship order: VerifiedByDesk). A guardian may also add a NEW child record from the app
// (CreatedByGuardian, not verified by a desk, no tenant); an existing record is linked only at a desk. Ending a link
// keeps the row, and a link never ends on its own (not at 18 either).
public class PatientGuardianship : BaseEntity
{
    public Guid GuardianPatientId { get; private set; }
    public Guid DependentPatientId { get; private set; }
    public GuardianRelationship Relationship { get; private set; }
    public bool VerifiedByDesk { get; private set; }
    public bool CreatedByGuardian { get; private set; }

    // The desk user (or, for an app-created link, the guardian's user) and the desk's tenant (null for an app link).
    public Guid VerifiedByUserId { get; private set; }
    public Guid? VerifiedAtTenantId { get; private set; }
    public DateTimeOffset VerifiedAtUtc { get; private set; }
    public DateTimeOffset? EndedAtUtc { get; private set; }
    public Guid? EndedByUserId { get; private set; }
    public string? EndReason { get; private set; }

    private PatientGuardianship() { }

    public bool IsActive => EndedAtUtc is null;

    public static PatientGuardianship CreateByGuardian(
        Guid? id, Guid guardianPatientId, Guid dependentPatientId, GuardianRelationship relationship, Guid guardianUserId, DateTimeOffset now)
    {
        if (guardianPatientId == dependentPatientId)
            throw new DomainException("VALIDATION_ERROR", "A patient cannot be their own guardian.", 400);

        var link = new PatientGuardianship
        {
            GuardianPatientId = guardianPatientId,
            DependentPatientId = dependentPatientId,
            Relationship = relationship,
            VerifiedByDesk = false,
            CreatedByGuardian = true,
            VerifiedByUserId = guardianUserId,
            VerifiedAtTenantId = null,
            VerifiedAtUtc = now
        };
        if (id is { } clientId)
            link.Id = clientId;
        return link;
    }

    public static PatientGuardianship LinkAtDesk(
        Guid? id, Guid guardianPatientId, Guid dependentPatientId, GuardianRelationship relationship, Guid staffUserId, Guid tenantId, DateTimeOffset now)
    {
        if (guardianPatientId == dependentPatientId)
            throw new DomainException("VALIDATION_ERROR", "A patient cannot be their own guardian.", 400);

        var link = new PatientGuardianship
        {
            GuardianPatientId = guardianPatientId,
            DependentPatientId = dependentPatientId,
            Relationship = relationship,
            VerifiedByDesk = true,
            VerifiedByUserId = staffUserId,
            VerifiedAtTenantId = tenantId,
            VerifiedAtUtc = now
        };
        if (id is { } clientId)
            link.Id = clientId;
        return link;
    }

    public void End(Guid byUserId, string reason, DateTimeOffset now)
    {
        if (EndedAtUtc is not null)
            throw new DomainException("DEPENDENT_LINK_NOT_FOUND", "The family link was already ended.", 404);

        EndedAtUtc = now;
        EndedByUserId = byUserId;
        EndReason = reason;
        UpdatedAt = now;
    }
}

// The tenant's letterhead for printing. The logo is a Ready image in the tenant's storage partition.
public class TenantBranding : BaseEntity
{
    public Guid TenantId { get; private set; }
    public string? DisplayName { get; private set; }
    public string? LegalName { get; private set; }
    public string? Address { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? TaxRegistrationNumber { get; private set; }
    public string? CommercialRegistrationNumber { get; private set; }
    public string? FooterText { get; private set; }
    public Guid? LogoFileId { get; private set; }

    private TenantBranding() { }

    public static TenantBranding Create(Guid tenantId) => new() { TenantId = tenantId };

    public void Update(
        string? displayName,
        string? legalName,
        string? address,
        string? phone,
        string? email,
        string? taxRegistrationNumber,
        string? commercialRegistrationNumber,
        string? footerText,
        DateTimeOffset now)
    {
        DisplayName = Clean(displayName);
        LegalName = Clean(legalName);
        Address = Clean(address);
        Phone = Clean(phone);
        Email = Clean(email);
        TaxRegistrationNumber = Clean(taxRegistrationNumber);
        CommercialRegistrationNumber = Clean(commercialRegistrationNumber);
        FooterText = Clean(footerText);
        UpdatedAt = now;
    }

    public void SetLogo(Guid? fileId, DateTimeOffset now)
    {
        LogoFileId = fileId;
        UpdatedAt = now;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
