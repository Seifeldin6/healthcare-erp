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

    public async Task<UserAccountSummary?> GetUserAccountAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        if (userId == Guid.Empty)
            return null;

        var user = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId && !u.IsDeleted)
            .Select(u => new { u.Id, u.TenantId, u.Role, u.FullName, u.IsActive })
            .FirstOrDefaultAsync(ct);

        return user is null
            ? null
            : new UserAccountSummary(user.Id, user.TenantId, user.Role.ToString(), user.FullName, user.IsActive);
    }

    public async Task<IReadOnlyDictionary<Guid, PatientBasicInfo>> GetPatientBasicsAsync(
        IEnumerable<Guid> patientIds,
        Guid? tenantId,
        CancellationToken ct = default)
    {
        var distinctIds = patientIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (distinctIds.Length == 0)
            return new Dictionary<Guid, PatientBasicInfo>();

        var rows = await (
            from p in _db.Patients.AsNoTracking()
            join u in _db.Users.AsNoTracking() on p.UserId equals u.Id
            where distinctIds.Contains(p.Id) && p.MergedIntoPatientId == null
            select new
            {
                p.Id,
                u.FullName,
                p.Gender,
                p.DateOfBirth,
                FileNumber = tenantId == null
                    ? null
                    : _db.PatientFileNumbers.Where(f => f.TenantId == tenantId && f.PatientId == p.Id).Select(f => (long?)f.Number).FirstOrDefault()
            }).ToListAsync(ct);

        return rows.ToDictionary(r => r.Id, r => new PatientBasicInfo(r.Id, r.FullName, r.Gender.ToString(), r.DateOfBirth, r.FileNumber));
    }

    public Task<bool> IsPatientMergedAsync(Guid patientId, CancellationToken ct = default)
        => _db.Patients.AsNoTracking().AnyAsync(p => p.Id == patientId && p.MergedIntoPatientId != null, ct);
}
