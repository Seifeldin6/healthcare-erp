using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

public class Patient : BaseEntity
{
    public Guid UserId { get; private set; }

    // The plaintext national ID of rows written before task 15b. The startup backfill encrypts and hashes it and then
    // clears it; nothing writes it any more.
    public string? LegacyNationalId { get; private set; }

    // Identity numbers are stored encrypted (IFieldEncryptor) with a keyed lookup hash for exact search and uniqueness, and
    // the last four characters for masked display. An Egyptian has a national ID; a foreigner a passport number with its
    // nationality; a child registered as a dependent may have neither.
    public byte[]? NationalIdCiphertext { get; private set; }
    public string? NationalIdKeyId { get; private set; }
    public byte[]? NationalIdHash { get; private set; }
    public string? NationalIdLast4 { get; private set; }

    public string? Nationality { get; private set; }
    public byte[]? PassportNumberCiphertext { get; private set; }
    public string? PassportNumberKeyId { get; private set; }
    public byte[]? PassportNumberHash { get; private set; }
    public string? PassportNumberLast4 { get; private set; }

    public DateOnly DateOfBirth { get; private set; }
    public Gender Gender { get; private set; }
    public BloodType BloodType { get; private set; }
    public decimal WeightKg { get; private set; }
    public decimal HeightCm { get; private set; }
    // Set when the weight came from a guardian's consultation request for this (dependent) patient.
    public DateTimeOffset? WeightRecordedAtUtc { get; private set; }
    public Guid? WeightRecordedByUserId { get; private set; }
    public string? EmergencyContactName { get; private set; }
    public string? EmergencyContactPhone { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    // Set when front desk staff registered the patient (no app account); only such a record can be merged away.
    public Guid? RegisteredByTenantId { get; private set; }

    // Set while this record is merged into another patient; searches resolve it to the target.
    public Guid? MergedIntoPatientId { get; private set; }

    private Patient() { }

    // A redelivered or older reading never replaces a newer one.
    public bool RecordWeight(decimal weightKg, DateTimeOffset recordedAtUtc, Guid recordedByUserId)
    {
        if (WeightRecordedAtUtc.HasValue && WeightRecordedAtUtc.Value >= recordedAtUtc)
            return false;

        WeightKg = weightKg;
        WeightRecordedAtUtc = recordedAtUtc;
        WeightRecordedByUserId = recordedByUserId;
        UpdatedAt = DateTimeOffset.UtcNow;
        return true;
    }

    public bool HasNationalId => NationalIdCiphertext is not null;

    public bool HasPassport => PassportNumberCiphertext is not null;

    public static Patient RegisterAtDesk(
        Guid? id,
        Guid userId,
        Guid tenantId,
        DateOnly dateOfBirth,
        Gender gender,
        string? emergencyContactName,
        string? emergencyContactPhone)
    {
        var patient = Create(userId, dateOfBirth, gender, BloodType.Unknown, 0m, 0m, emergencyContactName, emergencyContactPhone);
        if (id is { } clientId)
            patient.Id = clientId;
        patient.RegisteredByTenantId = tenantId;
        return patient;
    }

    // A child a guardian adds from the patient app: no history, no account of its own, and no registering tenant (a tenant's
    // file is opened by its first booking).
    public static Patient RegisterByGuardian(Guid? id, Guid userId, DateOnly dateOfBirth, Gender gender)
    {
        var patient = Create(userId, dateOfBirth, gender, BloodType.Unknown, 0m, 0m, null, null);
        if (id is { } clientId)
            patient.Id = clientId;
        return patient;
    }

    public void SetNationalId(ProtectedIdentifier nationalId)
    {
        NationalIdCiphertext = nationalId.Ciphertext;
        NationalIdKeyId = nationalId.KeyId;
        NationalIdHash = nationalId.LookupHash;
        NationalIdLast4 = nationalId.Last4;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetPassport(string nationality, ProtectedIdentifier passportNumber)
    {
        Nationality = nationality;
        PassportNumberCiphertext = passportNumber.Ciphertext;
        PassportNumberKeyId = passportNumber.KeyId;
        PassportNumberHash = passportNumber.LookupHash;
        PassportNumberLast4 = passportNumber.Last4;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    // Backfill of a legacy row. A legacy number whose hash another patient already holds (two spellings of one number
    // written before normalization) keeps its ciphertext without a lookup hash, so the unique index holds; the backfill
    // logs it for review.
    public void ReplaceLegacyNationalId(ProtectedIdentifier? nationalId, bool keepLookupHash)
    {
        if (nationalId is not null)
        {
            NationalIdCiphertext = nationalId.Ciphertext;
            NationalIdKeyId = nationalId.KeyId;
            NationalIdHash = keepLookupHash ? nationalId.LookupHash : null;
            NationalIdLast4 = nationalId.Last4;
        }

        LegacyNationalId = null;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkMergedInto(Guid targetPatientId, DateTimeOffset now)
    {
        MergedIntoPatientId = targetPatientId;
        UpdatedAt = now;
    }

    public void ClearMerge(DateTimeOffset now)
    {
        MergedIntoPatientId = null;
        UpdatedAt = now;
    }

    public static Patient Create(
        Guid userId,
        DateOnly dateOfBirth,
        Gender gender,
        BloodType bloodType,
        decimal weightKg,
        decimal heightCm,
        string? emergencyContactName,
        string? emergencyContactPhone)
    {
        return new Patient
        {
            UserId = userId,
            DateOfBirth = dateOfBirth,
            Gender = gender,
            BloodType = bloodType,
            WeightKg = weightKg,
            HeightCm = heightCm,
            EmergencyContactName = emergencyContactName,
            EmergencyContactPhone = emergencyContactPhone
        };
    }

    public static Patient Create(
        Guid id,
        Guid userId,
        DateOnly dateOfBirth,
        Gender gender,
        BloodType bloodType,
        decimal weightKg,
        decimal heightCm,
        string? emergencyContactName,
        string? emergencyContactPhone)
    {
        var patient = Create(userId, dateOfBirth, gender, bloodType, weightKg, heightCm, emergencyContactName, emergencyContactPhone);
        patient.Id = id;
        return patient;
    }
}
