using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Endpoints;

// The booking's care team: nurses assigned by Reception, the TenantAdmin or the booking's own doctor. An open assignment
// is what lets a nurse read the patient's clinical history (PATIENT HISTORY ACCESS), so every change is audited and
// written to the booking history.
public static class CareTeamEndpoints
{
    public static IEndpointRouteBuilder MapCareTeamEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings/bookings/{id:guid}/care-team")
            .RequireAuthorization(Policies.HospitalCareTeamWrite)
            .AllowWhenModuleReadOnly();

        group.MapPost("/", AssignNurse)
            .WithName("AssignHospitalBookingNurse")
            .WithSummary("Assigns a nurse of the booking's tenant to its care team (Confirmed, CheckedIn or Completed bookings). Accepts a client-generated id; assigning the same nurse again returns the open assignment.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "NURSE_NOT_ELIGIBLE", "INVALID_STATUS_TRANSITION", "DUPLICATE_RESOURCE")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapDelete("/{assignmentId:guid}", UnassignNurse)
            .WithName("UnassignHospitalBookingNurse")
            .WithSummary("Removes a nurse from the booking's care team; the nurse's access to the patient's history ends with it.")
            .WithErrorCodes("BOOKING_NOT_FOUND", "CARE_ASSIGNMENT_NOT_FOUND")
            .Produces<BookingResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> AssignNurse(
        Guid id,
        AssignCareTeamNurseRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, booking) = await LoadBookingAsync(id, currentUser, guard, db, httpContext, ct);
        if (error is not null)
            return error;

        var nurse = await userLookup.GetUserAccountAsync(request.NurseUserId, ct);
        if (nurse is null ||
            !nurse.IsActive ||
            !string.Equals(nurse.Role, Roles.Nurse, StringComparison.OrdinalIgnoreCase) ||
            nurse.TenantId != guard.StaffTenantId)
        {
            return Results.BadRequest(ErrorResponse.BadRequest("The user is not an active nurse of this booking's tenant.", code: "NURSE_NOT_ELIGIBLE", traceId: httpContext.TraceIdentifier));
        }

        if (request.Id is { } clientId && await db.BookingCareAssignments.IgnoreQueryFilters().AnyAsync(a => a.Id == clientId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A care team assignment with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        var actorId = currentUser.UserId!.Value;
        var alreadyAssigned = booking!.CareTeam.Any(a => a.IsActive && a.NurseUserId == nurse.UserId);
        var assignment = booking.AssignNurse(request.Id ?? Guid.NewGuid(), nurse.UserId, actorId, DateTimeOffset.UtcNow);
        if (!alreadyAssigned)
        {
            db.BookingCareAssignments.Add(assignment);
            db.BookingHistories.Add(BookingHistory.Create(
                booking.Id,
                BookingHistoryAction.CareTeamAssigned,
                actorId,
                currentUser.Role ?? SystemActor.UnknownRole,
                notes: $"Nurse {nurse.FullName} assigned to the care team."));
            await db.SaveChangesAsync(ct);

            await auditLogService.LogAsync(
                actorId,
                guard.StaffTenantId,
                ModuleNames.HospitalBookings,
                nameof(BookingCareAssignment),
                assignment.Id.ToString(),
                "AssignCareTeamNurse",
                null,
                JsonSerializer.Serialize(new { BookingId = booking.Id, booking.PatientId, assignment.NurseUserId, assignment.AssignedAtUtc }),
                null,
                ct);
        }

        var enriched = await BookingEndpoints.EnrichBookingsAsync([booking], db, userLookup, ct, includePatientNotes: guard.IsDoctor);
        return Results.Ok(enriched[0]);
    }

    private static async Task<IResult> UnassignNurse(
        Guid id,
        Guid assignmentId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, booking) = await LoadBookingAsync(id, currentUser, guard, db, httpContext, ct);
        if (error is not null)
            return error;

        var actorId = currentUser.UserId!.Value;
        var assignment = booking!.UnassignNurse(assignmentId, actorId, DateTimeOffset.UtcNow);
        var names = await userLookup.GetUserNamesByIdsAsync([assignment.NurseUserId], ct);
        db.BookingHistories.Add(BookingHistory.Create(
            booking.Id,
            BookingHistoryAction.CareTeamUnassigned,
            actorId,
            currentUser.Role ?? SystemActor.UnknownRole,
            notes: $"Nurse {names.GetValueOrDefault(assignment.NurseUserId) ?? assignment.NurseUserId.ToString()} removed from the care team."));
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            actorId,
            guard.StaffTenantId,
            ModuleNames.HospitalBookings,
            nameof(BookingCareAssignment),
            assignment.Id.ToString(),
            "UnassignCareTeamNurse",
            JsonSerializer.Serialize(new { BookingId = booking.Id, assignment.NurseUserId, Open = true }),
            JsonSerializer.Serialize(new { BookingId = booking.Id, assignment.NurseUserId, Open = false, assignment.UnassignedAtUtc }),
            null,
            ct);

        var enriched = await BookingEndpoints.EnrichBookingsAsync([booking], db, userLookup, ct, includePatientNotes: guard.IsDoctor);
        return Results.Ok(enriched[0]);
    }

    // Reception and the TenantAdmin manage any booking of their tenant; a Doctor only their own bookings.
    private static async Task<(IResult? Error, HospitalBooking? Booking)> LoadBookingAsync(
        Guid id,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return (Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized), null);

        var booking = await db.Bookings.Include(b => b.CareTeam).FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);
        if (booking is null || !await guard.OwnsCenterAsync(booking.HospitalCenterId, ct))
            return (HospitalAccessGuard.NotFound(httpContext, "Booking could not be found.", "BOOKING_NOT_FOUND"), null);

        if (guard.IsDoctor && booking.DoctorUserId != userId)
            return (HospitalAccessGuard.Forbidden(httpContext, "Only the booking's own doctor can change its care team."), null);

        return (null, booking);
    }

    internal static async Task<Dictionary<Guid, List<CareTeamMemberDto>>> LoadOpenCareTeamsAsync(
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IReadOnlyCollection<Guid> bookingIds,
        CancellationToken ct)
    {
        if (bookingIds.Count == 0)
            return [];

        var rows = await db.BookingCareAssignments.AsNoTracking()
            .Where(a => bookingIds.Contains(a.BookingId) && a.UnassignedAtUtc == null)
            .OrderBy(a => a.AssignedAtUtc)
            .Select(a => new { a.Id, a.BookingId, a.NurseUserId, a.AssignedAtUtc })
            .ToListAsync(ct);
        if (rows.Count == 0)
            return [];

        var names = await userLookup.GetUserNamesByIdsAsync(rows.Select(r => r.NurseUserId).Distinct(), ct);
        return rows
            .GroupBy(r => r.BookingId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(r => new CareTeamMemberDto(r.Id, r.NurseUserId, names.GetValueOrDefault(r.NurseUserId), r.AssignedAtUtc)).ToList());
    }
}
