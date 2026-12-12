namespace Erp.SharedKernel.Interfaces;

public interface IUserLookupService
{
    Task<IReadOnlyDictionary<Guid, string>> GetUserNamesByIdsAsync(
        IEnumerable<Guid> userIds,
        CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, string>> GetPatientNamesByIdsAsync(
        IEnumerable<Guid> patientIds,
        CancellationToken ct = default);

    Task<UserAccountSummary?> GetUserAccountAsync(
        Guid userId,
        CancellationToken ct = default);

    // Name, gender, date of birth and (when tenantId is given) the patient's file number at that tenant. No identity
    // numbers, contact data or clinical data. Unknown and merged-away patients are left out.
    Task<IReadOnlyDictionary<Guid, PatientBasicInfo>> GetPatientBasicsAsync(
        IEnumerable<Guid> patientIds,
        Guid? tenantId,
        CancellationToken ct = default);

    // True while the patient record is merged into another one (an undone merge clears it).
    Task<bool> IsPatientMergedAsync(
        Guid patientId,
        CancellationToken ct = default);
}

public sealed record PatientBasicInfo(
    Guid PatientId,
    string FullName,
    string Gender,
    DateOnly DateOfBirth,
    long? FileNumber)
{
    public bool IsMinorOn(DateOnly day)
        => DateOfBirth.AddYears(18) > day;
}

public sealed record UserAccountSummary(
    Guid UserId,
    Guid? TenantId,
    string Role,
    string FullName,
    bool IsActive);
