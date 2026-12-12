using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

// One row per grant, with the consent text version it was given for. A partial unique index allows one active (not
// withdrawn) grant per patient and type. Withdrawal never deletes the grant or any medical record.
public class PatientConsent : BaseEntity
{
    public Guid PatientId { get; private set; }
    public ConsentType ConsentType { get; private set; }
    public Guid DocumentVersionId { get; private set; }
    public ConsentMethod Method { get; private set; }
    public Guid? RecordedByUserId { get; private set; }
    public Guid? RecordedAtTenantId { get; private set; }
    public Guid? SignedFormFileId { get; private set; }
    public string? PaperReference { get; private set; }
    public DateTimeOffset GrantedAtUtc { get; private set; }
    public DateTimeOffset? WithdrawnAtUtc { get; private set; }
    public Guid? WithdrawnByUserId { get; private set; }
    public ConsentMethod? WithdrawalMethod { get; private set; }
    public uint RowVersion { get; private set; }

    private PatientConsent() { }

    public bool IsActive => WithdrawnAtUtc is null;

    public static PatientConsent GrantByPatient(Guid patientId, ConsentType consentType, Guid documentVersionId, DateTimeOffset now)
        => new()
        {
            PatientId = patientId,
            ConsentType = consentType,
            DocumentVersionId = documentVersionId,
            Method = ConsentMethod.PatientApp,
            GrantedAtUtc = now
        };

    // A guardian accepts the consent in the app for a child the guardian adds; RecordedByUserId is the guardian.
    public static PatientConsent GrantByGuardian(Guid patientId, ConsentType consentType, Guid documentVersionId, Guid guardianUserId, DateTimeOffset now)
        => new()
        {
            PatientId = patientId,
            ConsentType = consentType,
            DocumentVersionId = documentVersionId,
            Method = ConsentMethod.GuardianApp,
            RecordedByUserId = guardianUserId,
            GrantedAtUtc = now
        };

    // Telemedicine is agreed in the app before a consultation, never on paper at a desk.
    public static PatientConsent RecordSignedByStaff(
        Guid? id,
        Guid patientId,
        ConsentType consentType,
        Guid documentVersionId,
        Guid recordedByUserId,
        Guid recordedAtTenantId,
        Guid? signedFormFileId,
        string? paperReference,
        DateTimeOffset now)
    {
        if (consentType == ConsentType.Telemedicine)
            throw new DomainException("VALIDATION_ERROR", "Telemedicine consent is given by the patient in the app.", 400);

        return new PatientConsent
        {
            Id = id ?? Guid.NewGuid(),
            PatientId = patientId,
            ConsentType = consentType,
            DocumentVersionId = documentVersionId,
            Method = ConsentMethod.StaffRecordedSigned,
            RecordedByUserId = recordedByUserId,
            RecordedAtTenantId = recordedAtTenantId,
            SignedFormFileId = signedFormFileId,
            PaperReference = string.IsNullOrWhiteSpace(paperReference) ? null : paperReference.Trim(),
            GrantedAtUtc = now
        };
    }

    public void Withdraw(Guid byUserId, ConsentMethod method, DateTimeOffset now)
    {
        if (!IsActive)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The consent is already withdrawn.");

        WithdrawnAtUtc = now;
        WithdrawnByUserId = byUserId;
        WithdrawalMethod = method;
        UpdatedAt = now;
    }
}
