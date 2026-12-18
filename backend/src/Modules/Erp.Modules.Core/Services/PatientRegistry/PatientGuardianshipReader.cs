using Erp.Modules.Core.Data;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.PatientRegistry;

public sealed class PatientGuardianshipReader : IPatientGuardianshipReader
{
    private readonly CoreDbContext _db;

    public PatientGuardianshipReader(CoreDbContext db)
    {
        _db = db;
    }

    public Task<bool> IsGuardianOfAsync(Guid guardianPatientId, Guid dependentPatientId, CancellationToken ct = default)
        => _db.PatientGuardianships.AsNoTracking().AnyAsync(g =>
            g.GuardianPatientId == guardianPatientId &&
            g.DependentPatientId == dependentPatientId &&
            g.EndedAtUtc == null, ct);

    public Task<bool> IsDeskVerifiedGuardianOfAsync(Guid guardianPatientId, Guid dependentPatientId, CancellationToken ct = default)
        => _db.PatientGuardianships.AsNoTracking().AnyAsync(g =>
            g.GuardianPatientId == guardianPatientId &&
            g.DependentPatientId == dependentPatientId &&
            g.VerifiedByDesk &&
            g.EndedAtUtc == null, ct);

    public async Task<IReadOnlyList<Guid>> GetDependentIdsAsync(Guid guardianPatientId, CancellationToken ct = default)
        => await _db.PatientGuardianships.AsNoTracking()
            .Where(g => g.GuardianPatientId == guardianPatientId && g.EndedAtUtc == null)
            .Select(g => g.DependentPatientId)
            .ToListAsync(ct);
}
