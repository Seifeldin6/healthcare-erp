using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Services;

public sealed class HospitalCareRelationshipReader : IHospitalCareRelationshipReader
{
    public static readonly TimeSpan AccessWindowAfterVisit = TimeSpan.FromDays(30);

    private readonly HospitalBookingsDbContext _db;

    public HospitalCareRelationshipReader(HospitalBookingsDbContext db)
    {
        _db = db;
    }

    public async Task<bool> HasActiveCareRelationshipAsync(
        Guid patientId,
        Guid staffUserId,
        string staffRole,
        Guid? staffTenantId,
        CancellationToken ct = default)
    {
        if (staffTenantId is not { } tenantId || tenantId == Guid.Empty || staffUserId == Guid.Empty)
            return false;

        var isDoctor = string.Equals(staffRole, Roles.Doctor, StringComparison.OrdinalIgnoreCase);
        var isNurse = string.Equals(staffRole, Roles.Nurse, StringComparison.OrdinalIgnoreCase);
        if (!isDoctor && !isNurse)
            return false;

        var bookings = ActiveTenantBookings(patientId, tenantId);

        // The doctor of the booking, or a nurse with an open assignment on its care team.
        bookings = isDoctor
            ? bookings.Where(b => b.DoctorUserId == staffUserId)
            : bookings.Where(b => _db.BookingCareAssignments.Any(a => a.BookingId == b.Id && a.NurseUserId == staffUserId && a.UnassignedAtUtc == null));

        return await bookings.AnyAsync(ct);
    }

    public Task<bool> HasTenantBookingAsync(Guid patientId, Guid tenantId, CancellationToken ct = default)
        => tenantId == Guid.Empty
            ? Task.FromResult(false)
            : ActiveTenantBookings(patientId, tenantId).AnyAsync(ct);

    // A booking that never reached a completed visit grants access only until its scheduled end plus this grace period
    // (time to finish a visit that ran late), not for the 30 days that follow a real visit.
    public static readonly TimeSpan OpenBookingGrace = TimeSpan.FromHours(24);

    // Confirmed/CheckedIn/Completed means the booking passed confirmation; PendingPayment, Cancelled and NoShow never grant
    // access. The window runs until the scheduled end plus the grace period for an open booking, or 30 days after the
    // visit for a completed one.
    private IQueryable<HospitalBooking> ActiveTenantBookings(Guid patientId, Guid tenantId)
    {
        var now = DateTimeOffset.UtcNow;
        var windowStart = now - AccessWindowAfterVisit;
        var openBookingEndAfter = now - OpenBookingGrace;
        var tenantCenterIds = _db.HospitalCenters
            .AsNoTracking()
            .Where(h => h.TenantId == tenantId && !h.IsDeleted)
            .Select(h => h.Id);

        return _db.Bookings
            .AsNoTracking()
            .Where(b => b.PatientId == patientId &&
                        !b.IsDeleted &&
                        tenantCenterIds.Contains(b.HospitalCenterId) &&
                        (b.Status == BookingStatus.Confirmed ||
                         b.Status == BookingStatus.CheckedIn ||
                         b.Status == BookingStatus.Completed))
            .Where(b =>
                (b.Status != BookingStatus.Completed && b.ScheduledEndUtc >= openBookingEndAfter) ||
                (b.Status == BookingStatus.Completed &&
                 _db.ClinicalVisits.Any(v => v.BookingId == b.Id &&
                                             !v.IsDeleted &&
                                             (v.CompletedAtUtc ?? v.VisitedAtUtc) >= windowStart)));
    }
}
