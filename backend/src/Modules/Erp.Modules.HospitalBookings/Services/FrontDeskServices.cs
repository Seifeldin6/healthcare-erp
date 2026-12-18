using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Erp.Modules.HospitalBookings.Services;

public sealed class HospitalBookingsOptions
{
    public const string SectionName = "HospitalBookings";

    // Local time zone of working hours, waitlist days and the queue display day.
    public string TimeZone { get; set; } = "Africa/Cairo";

    public bool RemindersBackgroundEnabled { get; set; } = true;
    public int ReminderPollSeconds { get; set; } = 300;
    public int ReminderHoursBefore { get; set; } = 24;

    public int WaitlistOfferMinutes { get; set; } = 30;
    public int CheckInTokenMinutes { get; set; } = 10;
    public int CheckInOpensMinutesBefore { get; set; } = 120;

    // Base64 key for the signed booking links and check-in codes; derived from Jwt:Key when unset.
    public string? ActionTokenKey { get; set; }

    public TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}

public static class BookingActionPurposes
{
    public const string ConfirmAttendance = "confirm";
    public const string Cancel = "cancel";
    public const string CheckIn = "check-in";
}

public sealed record BookingActionClaims(string Purpose, Guid BookingId, DateTimeOffset ExpiresAtUtc);

// Signed, single-purpose, short-lived tokens bound to one booking (reminder confirm and cancel links, QR self check-in).
// Nothing is stored: the HMAC proves the server issued the token, the purpose and booking are inside it, and each action
// can happen once by its nature (a booking is confirmed, cancelled or checked in only once).
public sealed class BookingActionTokens
{
    private readonly byte[] _key;

    public BookingActionTokens(IOptions<HospitalBookingsOptions> options, IConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(options.Value.ActionTokenKey))
        {
            _key = Convert.FromBase64String(options.Value.ActionTokenKey);
        }
        else
        {
            var jwtKey = configuration["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key is required to sign booking links.");
            _key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(jwtKey), Encoding.UTF8.GetBytes("booking-action-tokens-v1"));
        }
    }

    public string Issue(string purpose, Guid bookingId, DateTimeOffset expiresAtUtc)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new TokenPayload(purpose, bookingId, expiresAtUtc.ToUnixTimeSeconds(), Convert.ToHexString(RandomNumberGenerator.GetBytes(6))));
        var signature = HMACSHA256.HashData(_key, payload);
        return $"{Base64Url(payload)}.{Base64Url(signature)}";
    }

    public bool TryValidate(string? token, string expectedPurpose, DateTimeOffset now, out BookingActionClaims claims)
    {
        claims = new BookingActionClaims(string.Empty, Guid.Empty, DateTimeOffset.MinValue);
        if (string.IsNullOrWhiteSpace(token) || token.Length > 1024)
            return false;

        var parts = token.Split('.');
        if (parts.Length != 2 || !TryFromBase64Url(parts[0], out var payload) || !TryFromBase64Url(parts[1], out var signature))
            return false;

        if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(_key, payload), signature))
            return false;

        TokenPayload? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<TokenPayload>(payload);
        }
        catch (JsonException)
        {
            return false;
        }

        if (parsed is null || parsed.P != expectedPurpose)
            return false;

        var expires = DateTimeOffset.FromUnixTimeSeconds(parsed.E);
        if (expires <= now)
            return false;

        claims = new BookingActionClaims(parsed.P, parsed.B, expires);
        return true;
    }

    private sealed record TokenPayload(string P, Guid B, long E, string N);

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryFromBase64Url(string value, out byte[] bytes)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
        bytes = [];
        try
        {
            bytes = Convert.FromBase64String(padded);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public static class FrontDeskSequences
{
    // Next receipt number of the branch. The upsert keeps the counter row locked until the payment's transaction ends, so
    // numbers are issued in commit order and a rolled-back payment gives its number back (no gaps).
    public static async Task<long> NextReceiptSequenceAsync(HospitalBookingsDbContext db, Guid hospitalCenterId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A receipt number is issued only inside the payment's transaction.");

        // Not composed (ToList), because PostgreSQL does not accept an INSERT inside a sub-select.
        var numbers = await db.Database
            .SqlQuery<long>($"""
                INSERT INTO hospital_bookings.receipt_counters ("HospitalCenterId", "LastNumber") VALUES ({hospitalCenterId}, 1)
                ON CONFLICT ("HospitalCenterId") DO UPDATE SET "LastNumber" = receipt_counters."LastNumber" + 1
                RETURNING "LastNumber" AS "Value"
                """)
            .ToListAsync(ct);
        return numbers.Single();
    }

    public static async Task AssignReceiptAsync(HospitalBookingsDbContext db, HospitalBooking booking, string? provisionalReference, CancellationToken ct)
    {
        if (booking.ReceiptSequence is not null)
            return;
        booking.AssignReceipt(await NextReceiptSequenceAsync(db, booking.HospitalCenterId, ct), provisionalReference);
    }

    // The caller's open drawer at the branch, if any; desk payments and desk refunds are attached to it.
    public static Task<Guid?> OpenShiftIdAsync(HospitalBookingsDbContext db, Guid cashierUserId, Guid hospitalCenterId, CancellationToken ct)
        => db.CashDrawerShifts.AsNoTracking()
            .Where(s => s.CashierUserId == cashierUserId && s.HospitalCenterId == hospitalCenterId && s.Status == CashDrawerShiftStatus.Open)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(ct);
}

public sealed record ScheduleRuleViolation(string Code, string Message);

// Working hours, vacations and holidays. Blocks are checked under a tenant-wide advisory lock taken shared by slot
// creation and exclusive by block creation, so a slot can never be published into a block that is being created.
public static class ScheduleRules
{
    public static Task LockTenantScheduleSharedAsync(HospitalBookingsDbContext db, Guid tenantId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared({TenantKey(tenantId)}, 15)", ct);

    public static Task LockTenantScheduleExclusiveAsync(HospitalBookingsDbContext db, Guid tenantId, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({TenantKey(tenantId)}, 15)", ct);

    public static async Task<ScheduleRuleViolation?> CheckAsync(
        HospitalBookingsDbContext db,
        Guid tenantId,
        Guid hospitalCenterId,
        Guid doctorUserId,
        IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> ranges,
        TimeZoneInfo timeZone,
        CancellationToken ct)
    {
        if (ranges.Count == 0)
            return null;

        var minStart = ranges.Min(r => r.Start);
        var maxEnd = ranges.Max(r => r.End);
        var blocks = await db.ScheduleBlocks.AsNoTracking()
            .Where(b => b.TenantId == tenantId &&
                        b.StartUtc < maxEnd && b.EndUtc > minStart &&
                        (b.DoctorUserId == doctorUserId ||
                         (b.DoctorUserId == null && (b.HospitalCenterId == null || b.HospitalCenterId == hospitalCenterId))))
            .Select(b => new { b.StartUtc, b.EndUtc })
            .ToListAsync(ct);
        if (ranges.Any(r => blocks.Any(b => b.StartUtc < r.End && b.EndUtc > r.Start)))
            return new ScheduleRuleViolation("SLOT_BLOCKED", "The time overlaps the doctor's vacation or a holiday.");

        var hours = await db.DoctorWorkingHours.AsNoTracking()
            .Where(w => w.DoctorUserId == doctorUserId && w.HospitalCenterId == hospitalCenterId)
            .Select(w => new { w.DayOfWeek, w.StartLocalTime, w.EndLocalTime })
            .ToListAsync(ct);
        if (hours.Count == 0)
            return null;

        foreach (var (start, end) in ranges)
        {
            var localStart = TimeZoneInfo.ConvertTime(start, timeZone);
            var localEnd = TimeZoneInfo.ConvertTime(end, timeZone);
            var fits = localStart.Date == localEnd.Date || localEnd.TimeOfDay == TimeSpan.Zero && localEnd.Date == localStart.Date.AddDays(1);
            var startTime = TimeOnly.FromTimeSpan(localStart.TimeOfDay);
            var endTime = localEnd.TimeOfDay == TimeSpan.Zero && localEnd.Date > localStart.Date ? TimeOnly.MaxValue : TimeOnly.FromTimeSpan(localEnd.TimeOfDay);
            if (!fits || !hours.Any(h => h.DayOfWeek == localStart.DayOfWeek && h.StartLocalTime <= startTime && endTime <= h.EndLocalTime))
                return new ScheduleRuleViolation("SLOT_OUTSIDE_WORKING_HOURS", "The time is outside the doctor's working hours at this branch.");
        }

        return null;
    }

    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo timeZone)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, timeZone).DateTime);

    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) LocalDayRange(DateOnly day, TimeZoneInfo timeZone)
    {
        var start = day.ToDateTime(TimeOnly.MinValue);
        var startUtc = new DateTimeOffset(start, timeZone.GetUtcOffset(start)).ToUniversalTime();
        var next = start.AddDays(1);
        var endUtc = new DateTimeOffset(next, timeZone.GetUtcOffset(next)).ToUniversalTime();
        return (startUtc, endUtc);
    }

    private static int TenantKey(Guid tenantId)
    {
        var bytes = tenantId.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
    }
}

public sealed record FollowUpEligibility(bool Eligible, int WindowDays, Guid? OriginalBookingId, DateTimeOffset? WindowEndsAtUtc);

public static class FollowUpRules
{
    // The latest completed visit of the patient with this doctor whose window still covers the new appointment and whose
    // free follow-up was not used yet (a cancelled follow-up gives the right back).
    public static async Task<FollowUpEligibility> CheckAsync(
        HospitalBookingsDbContext db,
        Guid tenantId,
        Guid patientId,
        Guid doctorUserId,
        DateTimeOffset appointmentStartUtc,
        CancellationToken ct)
    {
        var days = await db.DoctorFollowUpPolicies.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.DoctorUserId == doctorUserId)
            .Select(p => (int?)p.FreeFollowUpDays)
            .FirstOrDefaultAsync(ct) ?? 0;
        if (days <= 0)
            return new FollowUpEligibility(false, 0, null, null);

        var earliest = appointmentStartUtc.AddDays(-days);
        var tenantCenters = db.HospitalCenters.AsNoTracking().Where(h => h.TenantId == tenantId).Select(h => h.Id);
        var original = await (from b in db.Bookings.AsNoTracking()
                              join v in db.ClinicalVisits.AsNoTracking() on b.Id equals v.BookingId
                              where b.PatientId == patientId &&
                                    b.DoctorUserId == doctorUserId &&
                                    tenantCenters.Contains(b.HospitalCenterId) &&
                                    b.Status == BookingStatus.Completed &&
                                    !b.IsFreeFollowUp &&
                                    v.IsCompleted && !v.IsDeleted &&
                                    (v.CompletedAtUtc ?? v.VisitedAtUtc) >= earliest &&
                                    (v.CompletedAtUtc ?? v.VisitedAtUtc) <= appointmentStartUtc &&
                                    !db.Bookings.Any(f => f.FollowUpOfBookingId == b.Id && f.Status != BookingStatus.Cancelled)
                              orderby v.CompletedAtUtc descending
                              select new { b.Id, CompletedAt = v.CompletedAtUtc ?? v.VisitedAtUtc })
            .FirstOrDefaultAsync(ct);

        return original is null
            ? new FollowUpEligibility(false, days, null, null)
            : new FollowUpEligibility(true, days, original.Id, original.CompletedAt.AddDays(days));
    }
}

public static class TransactionExtensions
{
    // Uses the caller's transaction when there is one, otherwise opens one owned by the returned handle.
    public static async Task<IDbContextTransaction?> BeginIfNoneAsync(this HospitalBookingsDbContext db, CancellationToken ct)
        => db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
}
