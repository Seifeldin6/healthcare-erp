using Erp.Modules.HospitalBookings.Data;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Services;

// The cashier's open drawer at a branch, for desk money taken by other modules (Inpatient deposits).
public sealed class CashDrawerDirectory : ICashDrawerDirectory
{
    private readonly HospitalBookingsDbContext _db;

    public CashDrawerDirectory(HospitalBookingsDbContext db)
    {
        _db = db;
    }

    public Task<Guid?> GetOpenShiftIdAsync(Guid cashierUserId, Guid branchId, CancellationToken ct = default)
        => FrontDeskSequences.OpenShiftIdAsync(_db, cashierUserId, branchId, ct);
}

// The booking an admission request comes from (Inpatient validates the patient, the tenant and how far the visit got).
public sealed class OutpatientEncounterReader : IOutpatientEncounterReader
{
    private readonly HospitalBookingsDbContext _db;

    public OutpatientEncounterReader(HospitalBookingsDbContext db)
    {
        _db = db;
    }

    public async Task<OutpatientEncounterInfo?> GetEncounterAsync(Guid bookingId, CancellationToken ct = default)
    {
        var row = await (from b in _db.Bookings.AsNoTracking()
                         join h in _db.HospitalCenters.AsNoTracking() on b.HospitalCenterId equals h.Id
                         where b.Id == bookingId && !b.IsDeleted
                         select new
                         {
                             b.Id,
                             h.TenantId,
                             b.HospitalCenterId,
                             b.PatientId,
                             b.DoctorUserId,
                             b.Status,
                             CompletedAt = _db.ClinicalVisits
                                 .Where(v => v.BookingId == b.Id && !v.IsDeleted && v.IsCompleted)
                                 .Select(v => v.CompletedAtUtc)
                                 .FirstOrDefault()
                         }).FirstOrDefaultAsync(ct);

        return row is null
            ? null
            : new OutpatientEncounterInfo(row.Id, row.TenantId, row.HospitalCenterId, row.PatientId, row.DoctorUserId, row.Status.ToString(), row.CompletedAt);
    }
}
