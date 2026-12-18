using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Enums;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Services;

// rules.md section 8: a patient holds at most one slot per doctor per day and 3 slots in total at a time. One check for
// the hold route, the online booking claim and the waitlist offer. "Holding" counts every upcoming booking that is
// PendingPayment (an unexpired hold or a charge in progress), Confirmed or CheckedIn, so confirmed bookings count too
// (task 26 reading). Callers run it inside their transaction after LockAsync, so one patient's requests are counted one
// at a time and two parallel requests cannot both pass.
public static class PatientBookingLimits
{
    public const int MaxActivePerPatient = 3;
    public const string LimitReachedCode = "HOLD_LIMIT_REACHED";

    public static Task LockAsync(HospitalBookingsDbContext db, Guid patientId, CancellationToken ct)
    {
        var key = BitConverter.ToInt64(patientId.ToByteArray(), 0);
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", ct);
    }

    // True when the patient may take one more slot of this doctor starting at slotStartUtc. excludeSlotId is the slot the
    // request converts (a hold being paid), which must not count against itself.
    public static async Task<bool> AllowsAsync(
        HospitalBookingsDbContext db,
        Guid patientId,
        Guid doctorUserId,
        DateTimeOffset slotStartUtc,
        TimeZoneInfo timeZone,
        Guid? excludeSlotId,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var active = await db.Bookings.AsNoTracking()
            .Where(b => b.PatientId == patientId &&
                        !b.IsDeleted &&
                        b.ScheduledEndUtc > now &&
                        (excludeSlotId == null || b.ScheduleSlotId != excludeSlotId) &&
                        (b.Status == BookingStatus.Confirmed ||
                         b.Status == BookingStatus.CheckedIn ||
                         (b.Status == BookingStatus.PendingPayment &&
                          !db.ScheduleSlots.Any(s => s.Id == b.ScheduleSlotId && s.Status == HospitalSlotStatus.Held && s.HeldUntilUtc <= now))))
            .Select(b => new { b.DoctorUserId, b.ScheduledStartUtc })
            .ToListAsync(ct);

        if (active.Count >= MaxActivePerPatient)
            return false;

        var day = ScheduleRules.LocalDate(slotStartUtc, timeZone);
        var (dayStart, dayEnd) = ScheduleRules.LocalDayRange(day, timeZone);
        return !active.Any(b => b.DoctorUserId == doctorUserId && b.ScheduledStartUtc >= dayStart && b.ScheduledStartUtc < dayEnd);
    }
}
