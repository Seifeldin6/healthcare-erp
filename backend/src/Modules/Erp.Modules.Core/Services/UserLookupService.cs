using Erp.Modules.Core.Data;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

public sealed class UserLookupService : IUserLookupService
{
    private readonly CoreDbContext _db;

    public UserLookupService(CoreDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetUserNamesByIdsAsync(
        IEnumerable<Guid> userIds,
        CancellationToken ct = default)
    {
        var distinctIds = userIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (distinctIds.Length == 0)
            return new Dictionary<Guid, string>();

        return await _db.Users
            .AsNoTracking()
            .Where(u => distinctIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetPatientNamesByIdsAsync(
        IEnumerable<Guid> patientIds,
        CancellationToken ct = default)
    {
        var distinctIds = patientIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (distinctIds.Length == 0)
            return new Dictionary<Guid, string>();

        return await (
            from p in _db.Patients.AsNoTracking()
            join u in _db.Users.AsNoTracking() on p.UserId equals u.Id
            where distinctIds.Contains(p.Id)
            select new { p.Id, u.FullName }
        ).ToDictionaryAsync(x => x.Id, x => x.FullName, ct);
    }
}
