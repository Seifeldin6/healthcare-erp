using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.HospitalBookings.Endpoints;

// The waiting room: calling a patient in (the wait-time report runs from arrival to the first call), the display screen
// feed (queue numbers only, never names), and QR self check-in (the patient's app shows a short-lived code bound to the
// booking; a kiosk or the desk scans it).
public static class QueueEndpoints
{
    public static IEndpointRouteBuilder MapQueueEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings");

        group.MapPost("/bookings/{id:guid}/call-in", CallIn)
            .RequireAuthorization(Policies.TenantStaff)
            .AllowWhenModuleReadOnly()
            .WithName("CallInHospitalBooking")
            .WithSummary("Calls an arrived patient in (checked in, or a walk-in). The first call is the end of the wait; calling again only updates the display. A doctor calls only their own patients.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/queue-display", GetQueueDisplay)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("GetQueueDisplay")
            .WithSummary("Waiting-room screen feed for one branch (optionally one department) for today: numbers being served, numbers waiting and counts. Queue numbers only, never patient names. Poll it (for example every 10 seconds).")
            .WithErrorCodes("HOSPITAL_NOT_FOUND")
            .Produces<QueueDisplayResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        // A queue display device has no user and no token; the module gate (which needs a signed-in tenant user) does not
        // apply, so the handler checks the device's tenant itself.
        group.MapGet("/queue-display/device", GetDeviceQueueDisplay)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.QueueDisplay)
            .WithName("GetDeviceQueueDisplay")
            .WithSummary("The same waiting-room feed for a registered QueueDisplay device: send its key in the X-Display-Key header. Always the device's own branch (optionally one department); queue numbers only. The key works nowhere else.")
            .WithErrorCodes("DISPLAY_KEY_INVALID", "HOSPITAL_NOT_FOUND", ModuleGate.ModuleNotEnabledCode, "TOO_MANY_REQUESTS")
            .Produces<QueueDisplayResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/bookings/{id:guid}/check-in-token", IssueCheckInToken)
            .RequireAuthorization(Policies.PatientOnly)
            .WithoutIdempotency()
            .WithName("IssueSelfCheckInToken")
            .WithSummary("A short-lived code for the patient's own confirmed booking, shown as a QR code and scanned on arrival. Available from 2 hours before the start until the end of the appointment.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "CHECK_IN_NOT_AVAILABLE")
            .Produces<CheckInTokenResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/check-in/qr", CheckInWithQr)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .AllowWhenModuleReadOnly()
            .WithName("QrSelfCheckIn")
            .WithSummary("Checks a booking in from the scanned QR code (kiosk or desk of the booking's tenant).")
            .WithErrorCodes("ACTION_TOKEN_INVALID", "BOOKING_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> CallIn(
        Guid id,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null || !await guard.OwnsCenterAsync(booking.HospitalCenterId, ct) ||
            (guard.IsDoctor && booking.DoctorUserId != currentUser.UserId))
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");

        if (!booking.HasArrived)
            return Results.Conflict(ErrorResponse.Conflict($"Only an arrived patient can be called in (booking status '{booking.Status}').", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var firstCall = booking.CalledInAtUtc is null;
        booking.CallIn(DateTimeOffset.UtcNow);
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.CalledIn,
            currentUser.UserId!.Value,
            currentUser.Role ?? SystemActor.UnknownRole,
            notes: firstCall ? "Called in." : "Called again."));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(ErrorResponse.Conflict("The booking was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));
        }

        var enriched = await BookingEndpoints.EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> GetQueueDisplay(
        Guid hospitalCenterId,
        Guid? departmentId,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IOptions<HospitalBookingsOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var center = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == hospitalCenterId && !h.IsDeleted, ct);
        if (center is null || !guard.OwnsCenter(center))
            return HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND");

        return Results.Ok(await BuildQueueDisplayAsync(db, center, departmentId, options.Value, ct));
    }

    // The waiting-room screen itself: authenticated only by its QueueDisplay device key (X-Display-Key), never by a user
    // token, and always for the device's own branch. Any failure is the same 401, so the key cannot be probed.
    private static async Task<IResult> GetDeviceQueueDisplay(
        Guid? departmentId,
        IQueueDisplayDeviceAuthenticator displays,
        ITenantModuleAccess moduleAccess,
        HospitalBookingsDbContext db,
        IOptions<HospitalBookingsOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var credential = await displays.AuthenticateAsync(httpContext.Request.Headers[IQueueDisplayDeviceAuthenticator.HeaderName].ToString(), ct);
        if (credential is null)
        {
            return Results.Json(
                ErrorResponse.Unauthorized("The display key is not valid.", code: "DISPLAY_KEY_INVALID", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var access = await moduleAccess.GetAccessAsync(credential.TenantId, ModuleNames.HospitalBookings, ct);
        if (access == ModuleAccess.NotEnabled)
            return ModuleGate.Denied(access, httpContext);

        var center = await db.HospitalCenters.AsNoTracking()
            .FirstOrDefaultAsync(h => h.Id == credential.BranchId && h.TenantId == credential.TenantId && !h.IsDeleted && h.IsActive, ct);
        if (center is null)
            return HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND");

        return Results.Ok(await BuildQueueDisplayAsync(db, center, departmentId, options.Value, ct));
    }

    private static async Task<QueueDisplayResponse> BuildQueueDisplayAsync(
        HospitalBookingsDbContext db, HospitalCenter center, Guid? departmentId, HospitalBookingsOptions options, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var timeZone = options.ResolveTimeZone();
        var (dayStart, dayEnd) = ScheduleRules.LocalDayRange(ScheduleRules.LocalDate(now, timeZone), timeZone);

        var departments = await db.Departments.AsNoTracking()
            .Where(d => d.HospitalCenterId == center.Id && !d.IsDeleted && d.IsActive && (departmentId == null || d.Id == departmentId))
            .OrderBy(d => d.Name)
            .Select(d => new { d.Id, d.Name, d.RoomNumber })
            .ToListAsync(ct);
        var departmentIds = departments.Select(d => d.Id).ToList();

        // Patient identity is never selected: the screen is public.
        var rows = await db.Bookings.AsNoTracking()
            .Where(b => b.HospitalCenterId == center.Id && departmentIds.Contains(b.DepartmentId) && !b.IsDeleted &&
                        b.ScheduledStartUtc >= dayStart && b.ScheduledStartUtc < dayEnd &&
                        (b.Status == BookingStatus.CheckedIn || (b.Status == BookingStatus.Confirmed && b.ArrivedAtUtc != null)))
            .Select(b => new { b.DepartmentId, b.QueueNumber, b.DoctorName, b.Priority, b.LastCalledAtUtc, b.ArrivedAtUtc })
            .ToListAsync(ct);

        var items = departments.Select(d =>
        {
            var inDepartment = rows.Where(r => r.DepartmentId == d.Id).ToList();
            var called = inDepartment.Where(r => r.LastCalledAtUtc != null).OrderByDescending(r => r.LastCalledAtUtc).ToList();
            var waiting = inDepartment.Where(r => r.LastCalledAtUtc == null)
                .OrderByDescending(r => r.Priority)
                .ThenBy(r => r.QueueNumber)
                .ToList();
            return new QueueDisplayDepartment(
                d.Id,
                d.Name,
                d.RoomNumber,
                called.Take(3).Select(r => new QueueDisplayNumber(r.QueueNumber, r.DoctorName, r.LastCalledAtUtc)).ToList(),
                waiting.Take(10).Select(r => new QueueDisplayNumber(r.QueueNumber, r.DoctorName, null)).ToList(),
                waiting.Count);
        }).ToList();

        return new QueueDisplayResponse(center.Id, center.Name, now, items);
    }

    private static async Task<IResult> IssueCheckInToken(
        Guid id,
        PatientActor patientActor,
        HospitalBookingsDbContext db,
        BookingActionTokens tokens,
        IOptions<HospitalBookingsOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");
        if (!await patientActor.CanActForAsync(booking.PatientId, ct))
            return HospitalAccessGuard.Forbidden(httpContext);
        var now = DateTimeOffset.UtcNow;
        var opensAt = booking.ScheduledStartUtc.AddMinutes(-Math.Max(0, options.Value.CheckInOpensMinutesBefore));
        if (booking.Status != BookingStatus.Confirmed || now < opensAt || now > booking.ScheduledEndUtc)
        {
            return Results.Conflict(ErrorResponse.Conflict(
                "Self check-in opens 2 hours before a confirmed appointment and closes at its end.",
                code: "CHECK_IN_NOT_AVAILABLE",
                traceId: httpContext.TraceIdentifier));
        }

        var expires = now.AddMinutes(Math.Clamp(options.Value.CheckInTokenMinutes, 1, 30));
        if (expires > booking.ScheduledEndUtc)
            expires = booking.ScheduledEndUtc;

        // A guardian's code for a dependent is audited before it is handed out.
        patientActor.StageActionIfDependent(db, booking.PatientId, null, nameof(HospitalBooking), booking.Id.ToString(), new { Action = "IssueCheckInCode" });
        await db.SaveChangesAsync(ct);
        return Results.Ok(new CheckInTokenResponse(booking.Id, tokens.Issue(BookingActionPurposes.CheckIn, booking.Id, expires), expires));
    }

    private static async Task<IResult> CheckInWithQr(
        QrCheckInRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        BookingActionTokens tokens,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!tokens.TryValidate(request.Token, BookingActionPurposes.CheckIn, DateTimeOffset.UtcNow, out var claims))
            return InvalidToken(httpContext);

        // A code of another tenant's booking is answered as not found, so codes cannot be probed across tenants.
        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == claims.BookingId && !b.IsDeleted, ct);
        if (booking is null || !await guard.OwnsCenterAsync(booking.HospitalCenterId, ct))
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");

        if (booking.Status != BookingStatus.Confirmed)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot check in booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        booking.CheckIn();
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.CheckedIn,
            currentUser.UserId!.Value,
            currentUser.Role ?? Roles.Reception,
            notes: "QR self check-in."));
        db.AddAuditEntry(
            currentUser.UserId, currentUser.TenantId, ModuleNames.HospitalBookings, nameof(HospitalBooking), booking.Id.ToString(), "QrCheckIn",
            JsonSerializer.Serialize(new { Status = BookingStatus.Confirmed.ToString() }),
            JsonSerializer.Serialize(new { Status = booking.Status.ToString(), booking.ArrivedAtUtc, DeviceId = currentUser.DeviceId }),
            null);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(ErrorResponse.Conflict("The booking was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));
        }

        var enriched = await BookingEndpoints.EnrichBookingsAsync([booking], db, userLookup, ct);
        return Results.Ok(enriched[0]);
    }

    internal static IResult InvalidToken(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest("The code is invalid or expired.", code: "ACTION_TOKEN_INVALID", traceId: httpContext.TraceIdentifier));
}

public sealed record QrCheckInRequest(string Token);

public sealed record CheckInTokenResponse(Guid BookingId, string Token, DateTimeOffset ExpiresAtUtc);

public sealed record QueueDisplayNumber(int QueueNumber, string DoctorName, DateTimeOffset? CalledAtUtc);

public sealed record QueueDisplayDepartment(
    Guid DepartmentId,
    string DepartmentName,
    string? RoomNumber,
    IReadOnlyList<QueueDisplayNumber> NowServing,
    IReadOnlyList<QueueDisplayNumber> Waiting,
    int WaitingCount);

public sealed record QueueDisplayResponse(Guid HospitalCenterId, string HospitalName, DateTimeOffset GeneratedAtUtc, IReadOnlyList<QueueDisplayDepartment> Departments);
