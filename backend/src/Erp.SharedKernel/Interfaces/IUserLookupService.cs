namespace Erp.SharedKernel.Interfaces;

public interface IUserLookupService
{
    Task<IReadOnlyDictionary<Guid, string>> GetUserNamesByIdsAsync(
        IEnumerable<Guid> userIds,
        CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, string>> GetPatientNamesByIdsAsync(
        IEnumerable<Guid> patientIds,
        CancellationToken ct = default);
}
