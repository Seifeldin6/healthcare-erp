using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.HospitalBookings.Endpoints;

// Reminder links (confirm attendance, cancel), the waitlist and post-visit feedback.
public static class PatientExperienceEndpoints
{
    public static readonly TimeSpan FeedbackWindow = TimeSpan.FromDays(30);

    public static IEndpointRouteBuilder MapPatientExperienceEndpoints(this IEndpointRouteBuilder app)
    {
        var links = app.MapGroup("/api/hospital-bookings/booking-links");

        // Opened from a reminder email without signing in: the signed token is the only credential and acts only on its
        // own booking, for its own purpose, until the appointment starts.
        links.MapPost("/confirm", ConfirmByLink)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.BookingLinks)
            .AllowWhenModuleReadOnly()
            .WithName("ConfirmAttendanceByLink")
            .WithErrorCodes("ACTION_TOKEN_INVALID", "INVALID_STATUS_TRANSITION")
            .Produces<BookingLinkResult>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        links.MapPost("/cancel", CancelByLink)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.BookingLinks)
            .AllowWhenModuleReadOnly()
            .WithName("CancelBookingByLink")
            .WithSummary("Cancels the booking as its patient: refundable only at least 24 hours before the start, like a cancellation in the app.")
            .WithErrorCodes("ACTION_TOKEN_INVALID", "ALREADY_CANCELLED", "CANNOT_CANCEL_COMPLETED", "INVALID_STATUS_TRANSITION", "PAYMENT_IN_PROGRESS")
            .Produces<BookingLinkResult>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        var group = app.MapGroup("/api/hospital-bookings");

        group.MapPost("/bookings/{id:guid}/confirm-attendance", ConfirmAttendance)
            .RequireAuthorization(Policies.PatientOnly)
            .AllowWhenModuleReadOnly()
            .WithName("ConfirmHospitalBookingAttendance")
            .WithErrorCodes("BOOKING_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/waitlist", JoinWaitlist)
            .RequireAuthorization(Policies.PatientOnly)
            .RequireLegalAcceptance()
            .WithName("JoinHospitalWaitlist")
            .WithSummary("Waits for a slot of a doctor at a branch on a local day. A released slot is held for the first eligible patient and offered (WAITLIST_SLOT_OFFERED); paying the pending booking books it.")
            .WithErrorCodes("HOSPITAL_NOT_FOUND", "DOCTOR_NOT_FOUND", "MODULE_NOT_ENABLED", "SUBSCRIPTION_INACTIVE", "WAITLIST_ALREADY_JOINED")
            .Produces<WaitlistEntryResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/waitlist/me", GetMyWaitlist)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("GetMyHospitalWaitlist")
            .Produces<PagedResult<WaitlistEntryResponse>>(StatusCodes.Status200OK);

        group.MapDelete("/waitlist/{entryId:guid}", LeaveWaitlist)
            .RequireAuthorization(Policies.PatientOnly)
            .AllowWhenModuleReadOnly()
            .WithName("LeaveHospitalWaitlist")
            .WithSummary("Leaves the waitlist. An open offer is released (its pending booking is cancelled) and goes to the next patient.")
            .WithErrorCodes("WAITLIST_ENTRY_NOT_FOUND", "INVALID_STATUS_TRANSITION", "PAYMENT_IN_PROGRESS")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/waitlist", ListWaitlist)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("ListHospitalWaitlist")
            .WithErrorCodes("HOSPITAL_NOT_FOUND")
            .Produces<PagedResult<WaitlistEntryResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/bookings/{id:guid}/feedback", SubmitFeedback)
            .RequireAuthorization(Policies.PatientOnly)
            .AllowWhenModuleReadOnly()
            .WithName("SubmitVisitFeedback")
            .WithSummary("Rating (1 to 5) and an optional comment for the patient's own completed visit, once, within 30 days. Seen by the clinic only, without the patient's identity.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "FEEDBACK_NOT_ALLOWED", "FEEDBACK_ALREADY_SUBMITTED")
            .Produces<VisitFeedbackResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/feedback", ListFeedback)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("ListVisitFeedback")
            .Produces<PagedResult<VisitFeedbackResponse>>(StatusCodes.Status200OK);

        return app;
    }

    private static async Task<IResult> ConfirmByLink(
        BookingLinkRequest request,
        HospitalBookingsDbContext db,
        BookingActionTokens tokens,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!tokens.TryValidate(request.Token, BookingActionPurposes.ConfirmAttendance, DateTimeOffset.UtcNow, out var claims))
            return QueueEndpoints.InvalidToken(httpContext);

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == claims.BookingId && !b.IsDeleted, ct);
        if (booking is null)
            return QueueEndpoints.InvalidToken(httpContext);

        var error = await ConfirmAsync(db, booking, SystemActor.UserId, Roles.Patient, "Attendance confirmed through the reminder link.", httpContext, ct);
        return error ?? Results.Ok(LinkResult(booking, refundEligible: null));
    }

    private static async Task<IResult> CancelByLink(
        BookingLinkRequest request,
        HospitalBookingsDbContext db,
        BookingActionTokens tokens,
        IIntegrationEventDispatcher events,
        WaitlistOffers waitlist,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!tokens.TryValidate(request.Token, BookingActionPurposes.Cancel, DateTimeOffset.UtcNow, out var claims))
            return QueueEndpoints.InvalidToken(httpContext);

        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == claims.BookingId && !b.IsDeleted, ct);
        var hospital = booking is null ? null : await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == booking.HospitalCenterId, ct);
        if (booking is null || hospital is null)
            return QueueEndpoints.InvalidToken(httpContext);

        if (booking.Status == BookingStatus.Cancelled)
            return Results.Conflict(ErrorResponse.Conflict("This booking has already been cancelled.", code: "ALREADY_CANCELLED", traceId: httpContext.TraceIdentifier));
        if (booking.Status == BookingStatus.Completed)
            return Results.Conflict(ErrorResponse.Conflict("Completed bookings cannot be cancelled.", code: "CANNOT_CANCEL_COMPLETED", traceId: httpContext.TraceIdentifier));
        if (booking.Status is not (BookingStatus.Confirmed or BookingStatus.CheckedIn))
            return Results.Conflict(ErrorResponse.Conflict($"Cannot cancel booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "Cancelled by the patient through the reminder link." : request.Reason.Trim();
        var outcome = await BookingEndpoints.CancelCoreAsync(db, booking, hospital, reason, SystemActor.UserId, Roles.Patient,
            cancelledByPatient: true, receptionNeedsApproval: false, ct, staged => db.AddAuditEntry(
                null, hospital.TenantId, ModuleNames.HospitalBookings, nameof(HospitalBooking), booking.Id.ToString(), "CancelByBookingLink", null,
                JsonSerializer.Serialize(new { Status = booking.Status.ToString(), PaymentStatus = booking.PaymentStatus.ToString(), staged.IsRefundEligible, booking.PatientId }),
                reason));
        await events.FlushPendingAsync(ct);

        if (outcome.ReleasedSlotId is { } slotId)
            await waitlist.TryOfferAsync(slotId, ct);

        return Results.Ok(LinkResult(booking, outcome.IsRefundEligible));
    }

    private static async Task<IResult> ConfirmAttendance(
        Guid id,
        ICurrentUserService currentUser,
        PatientActor patientActor,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");
        if (!await patientActor.CanActForAsync(booking.PatientId, ct))
            return HospitalAccessGuard.Forbidden(httpContext);
        patientActor.StageActionIfDependent(db, booking.PatientId, null, nameof(HospitalBooking), booking.Id.ToString(),
            new { Action = "ConfirmAttendance" });

        var error = await ConfirmAsync(db, booking, currentUser.UserId!.Value, Roles.Patient, "Attendance confirmed in the app.", httpContext, ct);
        if (error is not null)
            return error;

        // When attendance was already confirmed nothing was saved, but a guardian's repeat still returns the dependent's
        // booking, so the staged audit entry is saved here.
        if (db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(ct);

        var enriched = await BookingEndpoints.EnrichBookingsAsync([booking], db, userLookup, ct, includePatientNotes: true);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult?> ConfirmAsync(HospitalBookingsDbContext db, HospitalBooking booking, Guid actorUserId, string actorRole, string note, HttpContext httpContext, CancellationToken ct)
    {
        if (booking.Status != BookingStatus.Confirmed)
            return Results.Conflict(ErrorResponse.Conflict($"Cannot confirm attendance for a booking in status '{booking.Status}'.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        if (booking.AttendanceConfirmedAtUtc is not null)
            return null;

        booking.ConfirmAttendance(DateTimeOffset.UtcNow);
        db.BookingHistories.Add(BookingHistory.Create(booking.Id, BookingHistoryAction.AttendanceConfirmed, actorUserId, actorRole, notes: note));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(ErrorResponse.Conflict("The booking was changed by another request. Try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));
        }

        return null;
    }

    private static async Task<IResult> JoinWaitlist(
        JoinWaitlistRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        ITenantModuleAccess moduleAccess,
        ISubscriptionStatusChecker subscriptionChecker,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } patientId)
            return Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));

        var center = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == request.HospitalCenterId && !h.IsDeleted && h.IsActive, ct);
        if (center is null)
            return HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND");

        var access = await moduleAccess.GetAccessAsync(center.TenantId, ModuleNames.HospitalBookings, ct);
        if (access != ModuleAccess.Enabled)
            return ModuleGate.Denied(access, httpContext);
        if (!await subscriptionChecker.IsTenantSubscriptionActiveAsync(center.TenantId, ct))
            return Results.Json(ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var doctor = await userLookup.GetUserAccountAsync(request.DoctorUserId, ct);
        if (doctor is not { IsActive: true } || doctor.TenantId != center.TenantId || !string.Equals(doctor.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase))
            return HospitalAccessGuard.NotFound(httpContext, "Doctor could not be found in this hospital's tenant.", "DOCTOR_NOT_FOUND");

        var entry = WaitlistEntry.Join(center.TenantId, center.Id, request.DoctorUserId, patientId, request.Date);
        db.WaitlistEntries.Add(entry);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(ErrorResponse.Conflict("You are already waiting for this doctor on this day.", code: "WAITLIST_ALREADY_JOINED", traceId: httpContext.TraceIdentifier));
        }

        return Results.Created($"/api/v1/hospital-bookings/waitlist/{entry.Id}", ToResponse(entry, null));
    }

    private static async Task<IResult> GetMyWaitlist(
        int? pageNumber,
        int? pageSize,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        CancellationToken ct)
    {
        var patientId = currentUser.PatientId ?? Guid.Empty;
        var page = await db.WaitlistEntries.AsNoTracking()
            .Where(w => w.PatientId == patientId)
            .OrderByDescending(w => w.CreatedAt)
            .ThenBy(w => w.Id)
            .ToPagedResultAsync(new OptionalPaging { PageNumber = pageNumber, PageSize = pageSize }, ct);
        return Results.Ok(PagedResult<WaitlistEntryResponse>.Create(page.Items.Select(w => ToResponse(w, null)).ToList(), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> LeaveWaitlist(
        Guid entryId,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IIntegrationEventDispatcher events,
        WaitlistOffers waitlist,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var entry = await db.WaitlistEntries.FirstOrDefaultAsync(w => w.Id == entryId && w.PatientId == currentUser.PatientId, ct);
        if (entry is null)
            return HospitalAccessGuard.NotFound(httpContext, "The waitlist entry could not be found.", "WAITLIST_ENTRY_NOT_FOUND");
        if (!entry.IsActive)
            return Results.Conflict(ErrorResponse.Conflict($"A waitlist entry in status '{entry.Status}' cannot be cancelled.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        Guid? releasedSlotId = null;
        if (entry.Status == WaitlistStatus.Offered && entry.OfferedBookingId is { } offeredBookingId)
        {
            var booking = await db.Bookings.FirstOrDefaultAsync(b => b.Id == offeredBookingId && b.Status == BookingStatus.PendingPayment, ct);
            var hospital = booking is null ? null : await db.HospitalCenters.AsNoTracking().FirstAsync(h => h.Id == booking.HospitalCenterId, ct);
            if (booking is not null && hospital is not null)
            {
                var outcome = await BookingEndpoints.CancelCoreAsync(db, booking, hospital, "Waitlist offer declined by the patient.", currentUser.UserId!.Value, Roles.Patient,
                    cancelledByPatient: true, receptionNeedsApproval: false, ct);
                releasedSlotId = outcome.ReleasedSlotId;
                await events.FlushPendingAsync(ct);
            }
        }

        // CancelCoreAsync already closed an open offer; reload to cancel a plain waiting entry.
        await db.Entry(entry).ReloadAsync(ct);
        if (entry.IsActive)
        {
            entry.Cancel(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct);
        }

        if (releasedSlotId is { } slotId)
            await waitlist.TryOfferAsync(slotId, ct);

        return Results.NoContent();
    }

    private static async Task<IResult> ListWaitlist(
        int? pageNumber,
        int? pageSize,
        Guid hospitalCenterId,
        Guid? doctorUserId,
        DateOnly? date,
        WaitlistStatus? status,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!await guard.OwnsCenterAsync(hospitalCenterId, ct))
            return HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND");

        var query = db.WaitlistEntries.AsNoTracking().Where(w => w.HospitalCenterId == hospitalCenterId);

        // A doctor sees only the patients waiting for them.
        if (guard.IsDoctor)
            doctorUserId = currentUser.UserId;
        if (doctorUserId is { } doctorId)
            query = query.Where(w => w.DoctorUserId == doctorId);
        if (date is { } day)
            query = query.Where(w => w.PreferredDate == day);
        query = status is { } statusValue ? query.Where(w => w.Status == statusValue) : query.Where(w => w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered);

        var page = await query.OrderBy(w => w.PreferredDate).ThenBy(w => w.CreatedAt).ThenBy(w => w.Id).ToPagedResultAsync(new OptionalPaging { PageNumber = pageNumber, PageSize = pageSize }, ct);
        var names = await userLookup.GetPatientNamesByIdsAsync(page.Items.Select(w => w.PatientId), ct);
        return Results.Ok(PagedResult<WaitlistEntryResponse>.Create(
            page.Items.Select(w => ToResponse(w, names.GetValueOrDefault(w.PatientId))).ToList(), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> SubmitFeedback(
        Guid id,
        SubmitFeedbackRequest request,
        ICurrentUserService currentUser,
        PatientActor patientActor,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var booking = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null)
            return HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND");
        if (!await patientActor.CanActForAsync(booking.PatientId, ct))
            return HospitalAccessGuard.Forbidden(httpContext);

        var completedAt = await db.ClinicalVisits.AsNoTracking()
            .Where(v => v.BookingId == booking.Id && v.IsCompleted && !v.IsDeleted)
            .Select(v => v.CompletedAtUtc ?? v.VisitedAtUtc)
            .FirstOrDefaultAsync(ct);
        var now = DateTimeOffset.UtcNow;
        if (booking.Status != BookingStatus.Completed || completedAt == default || now - completedAt > FeedbackWindow)
            return Results.Conflict(ErrorResponse.Conflict("Feedback is accepted only for your own completed visit, within 30 days.", code: "FEEDBACK_NOT_ALLOWED", traceId: httpContext.TraceIdentifier));

        if (await db.VisitFeedback.AsNoTracking().AnyAsync(f => f.BookingId == booking.Id, ct))
            return FeedbackAlreadySubmitted(httpContext);

        var tenantId = await db.HospitalCenters.AsNoTracking().Where(h => h.Id == booking.HospitalCenterId).Select(h => h.TenantId).FirstAsync(ct);
        var feedback = VisitFeedback.Submit(booking, tenantId, request.Rating, request.Comment, now);
        db.VisitFeedback.Add(feedback);
        patientActor.StageActionIfDependent(db, booking.PatientId, tenantId, nameof(HospitalBooking), booking.Id.ToString(),
            new { Action = "SubmitFeedback" });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return FeedbackAlreadySubmitted(httpContext);
        }

        return Results.Created($"/api/v1/hospital-bookings/bookings/{booking.Id}/feedback", ToResponse(feedback, null));
    }

    private static async Task<IResult> ListFeedback(
        int? pageNumber,
        int? pageSize,
        Guid? hospitalCenterId,
        Guid? doctorUserId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");

        var query = db.VisitFeedback.AsNoTracking().Where(f => f.TenantId == tenantId);
        if (hospitalCenterId is { } centerId)
            query = query.Where(f => f.HospitalCenterId == centerId);
        if (doctorUserId is { } doctorId)
            query = query.Where(f => f.DoctorUserId == doctorId);
        if (from is { } fromValue)
            query = query.Where(f => f.SubmittedAtUtc >= fromValue.ToUniversalTime());
        if (to is { } toValue)
            query = query.Where(f => f.SubmittedAtUtc <= toValue.ToUniversalTime());

        var page = await query.OrderByDescending(f => f.SubmittedAtUtc).ThenBy(f => f.Id).ToPagedResultAsync(new OptionalPaging { PageNumber = pageNumber, PageSize = pageSize }, ct);
        var departmentIds = page.Items.Select(f => f.DepartmentId).Distinct().ToArray();
        var departments = await db.Departments.AsNoTracking()
            .Where(d => departmentIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        return Results.Ok(PagedResult<VisitFeedbackResponse>.Create(
            page.Items.Select(f => ToResponse(f, departments.GetValueOrDefault(f.DepartmentId))).ToList(), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static BookingLinkResult LinkResult(HospitalBooking booking, bool? refundEligible)
        => new(booking.BookingNumber, booking.ScheduledStartUtc, booking.Status.ToString(), booking.AttendanceConfirmedAtUtc is not null, refundEligible);

    private static WaitlistEntryResponse ToResponse(WaitlistEntry w, string? patientName)
        => new(w.Id, w.HospitalCenterId, w.DoctorUserId, w.PatientId, patientName, w.PreferredDate, w.Status.ToString(), w.OfferedSlotId, w.OfferedBookingId, w.OfferExpiresAtUtc, w.CreatedAt);

    private static VisitFeedbackResponse ToResponse(VisitFeedback f, string? departmentName)
        => new(f.Id, f.HospitalCenterId, f.DepartmentId, departmentName, f.DoctorUserId, f.DoctorName, f.Rating, f.Comment, f.SubmittedAtUtc);

    private static IResult FeedbackAlreadySubmitted(HttpContext httpContext)
        => Results.Conflict(ErrorResponse.Conflict("Feedback for this visit was already submitted.", code: "FEEDBACK_ALREADY_SUBMITTED", traceId: httpContext.TraceIdentifier));
}

public sealed record BookingLinkRequest(string Token, string? Reason = null);

// What a reminder link may show without signing in: no patient, doctor, clinic or clinical detail.
public sealed record BookingLinkResult(string BookingNumber, DateTimeOffset ScheduledStartUtc, string Status, bool AttendanceConfirmed, bool? RefundEligible);

public sealed record JoinWaitlistRequest(Guid HospitalCenterId, Guid DoctorUserId, DateOnly Date);

public sealed record WaitlistEntryResponse(
    Guid Id,
    Guid HospitalCenterId,
    Guid DoctorUserId,
    Guid PatientId,
    string? PatientName,
    DateOnly PreferredDate,
    string Status,
    Guid? OfferedSlotId,
    Guid? OfferedBookingId,
    DateTimeOffset? OfferExpiresAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record SubmitFeedbackRequest(int Rating, string? Comment = null);

// The clinic sees the rating and comment with the doctor and department, never the patient or the booking.
public sealed record VisitFeedbackResponse(
    Guid Id,
    Guid HospitalCenterId,
    Guid DepartmentId,
    string? DepartmentName,
    Guid DoctorUserId,
    string DoctorName,
    int Rating,
    string? Comment,
    DateTimeOffset SubmittedAtUtc);
