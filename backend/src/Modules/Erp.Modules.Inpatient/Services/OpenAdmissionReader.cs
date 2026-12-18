using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Inpatient.Services;

public sealed class OpenAdmissionReader : IOpenAdmissionReader
{
    private readonly InpatientDbContext _db;

    public OpenAdmissionReader(InpatientDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<Guid>> GetOpenAdmissionIdsAsync(Guid tenantId, Guid patientId, CancellationToken ct = default)
        => await _db.Admissions.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.PatientId == patientId &&
                        (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeOrdered))
            .Select(a => a.Id)
            .ToListAsync(ct);
}
