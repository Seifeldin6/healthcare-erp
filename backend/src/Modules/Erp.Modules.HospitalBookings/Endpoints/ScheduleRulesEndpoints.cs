using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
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

// Doctor working hours, vacations and holidays (they block new slots), and the per-doctor free follow-up window.
// TenantAdmin and Reception manage any doctor of their tenant; a doctor manages only their own hours and vacations.
public static class ScheduleRulesEndpoints
{
    public static IEndpointRouteBuilder MapScheduleRulesEndpoints(this IEndpointRouteBuilder app)
    {
        var doctors = app.MapGroup("/api/hospital-bookings/doctors/{doctorUserId:guid}");

        doctors.MapGet("/working-hours", GetWorkingHours)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("GetDoctorWorkingHours")
            .WithErrorCodes("HOSPITAL_NOT_FOUND", "DOCTOR_NOT_FOUND")
            .Produces<DoctorWorkingHoursResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        doctors.MapPut("/working-hours", SetWorkingHours)
            .RequireAuthorization(Policies.HospitalSlotWrite)
            .RequireLegalAcceptance()
            .WithName("SetDoctorWorkingHours")
            .WithSummary("Replaces the doctor's weekly working hours at one branch (local time). New slots must fit inside them; an empty list removes the restriction. Existing slots and bookings are not changed.")
            .WithErrorCodes("HOSPITAL_NOT_FOUND", "DOCTOR_NOT_FOUND")
            .Produces<DoctorWorkingHoursResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        doctors.MapGet("/follow-up-policy", GetFollowUpPolicy)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("GetDoctorFollowUpPolicy")
            .WithErrorCodes("DOCTOR_NOT_FOUND")
            .Produces<FollowUpPolicyResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        doctors.MapPut("/follow-up-policy", SetFollowUpPolicy)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("SetDoctorFollowUpPolicy")
            .WithSummary("Sets the doctor's free follow-up window in days (0 switches it off). Audited.")
            .WithErrorCodes("DOCTOR_NOT_FOUND")
            .Produces<FollowUpPolicyResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        app.MapGet("/api/hospital-bookings/patients/{patientId:guid}/follow-up-eligibility", GetFollowUpEligibility)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .WithName("GetPatientFollowUpEligibility")
            .WithErrorCodes("DOCTOR_NOT_FOUND", "TENANT_REQUIRED")
            .Produces<FollowUpEligibility>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        app.MapGet("/api/hospital-bookings/patients/me/follow-up-eligibility", GetMyFollowUpEligibility)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("GetMyFollowUpEligibility")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "HOSPITAL_NOT_FOUND")
            .Produces<FollowUpEligibility>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        var blocks = app.MapGroup("/api/hospital-bookings/schedule-blocks");

        blocks.MapGet("/", ListBlocks)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("ListScheduleBlocks")
            .Produces<PagedResult<ScheduleBlockResponse>>(StatusCodes.Status200OK);

        blocks.MapPost("/", CreateBlock)
            .RequireAuthorization(Policies.HospitalSlotWrite)
            .RequireLegalAcceptance()
            .WithName("CreateScheduleBlock")
            .WithSummary("Adds a doctor's vacation or a holiday (one branch, or the whole tenant). Available slots inside it are withdrawn; booked and held slots are never cancelled: the response lists them and the front desk and doctor are notified to reschedule.")
            .WithErrorCodes("HOSPITAL_NOT_FOUND", "DOCTOR_NOT_FOUND")
            .Produces<ScheduleBlockCreatedResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        blocks.MapDelete("/{blockId:guid}", DeleteBlock)
            .RequireAuthorization(Policies.HospitalSlotWrite)
            .RequireLegalAcceptance()
            .WithName("DeleteScheduleBlock")
            .WithSummary("Removes a vacation or holiday; withdrawn slots are not republished.")
            .WithErrorCodes("SCHEDULE_BLOCK_NOT_FOUND")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetWorkingHours(
        Guid doctorUserId,
        Guid hospitalCenterId,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IOptions<HospitalBookingsOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, center) = await LoadCenterAndDoctorAsync(hospitalCenterId, doctorUserId, guard, db, userLookup, httpContext, ct);
        if (error is not null)
            return error;

        return Results.Ok(await WorkingHoursResponseAsync(db, center!.Id, doctorUserId, options.Value.TimeZone, ct));
    }

    private static async Task<IResult> SetWorkingHours(
        Guid doctorUserId,
        SetWorkingHoursRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IOptions<HospitalBookingsOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.IsDoctor && doctorUserId != currentUser.UserId)
            return HospitalAccessGuard.Forbidden(httpContext, "Doctors can only set their own working hours.");

        var (error, center) = await LoadCenterAndDoctorAsync(request.HospitalCenterId, doctorUserId, guard, db, userLookup, httpContext, ct);
        if (error is not null)
            return error;

        var existing = await db.DoctorWorkingHours
            .Where(w => w.DoctorUserId == doctorUserId && w.HospitalCenterId == center!.Id)
            .ToListAsync(ct);
        var before = existing.Select(w => new { Day = w.DayOfWeek.ToString(), w.StartLocalTime, w.EndLocalTime }).ToList();
        foreach (var row in existing)
            row.SoftDelete(currentUser.UserId?.ToString());
        foreach (var day in request.Days)
            db.DoctorWorkingHours.Add(Entities.DoctorWorkingHours.Create(center!.TenantId, center.Id, doctorUserId, day.DayOfWeek, day.Start, day.End));
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId, center!.TenantId, ModuleNames.HospitalBookings, "DoctorWorkingHours", doctorUserId.ToString(), "SetDoctorWorkingHours",
            JsonSerializer.Serialize(new { HospitalCenterId = center.Id, Days = before }),
            JsonSerializer.Serialize(new { HospitalCenterId = center.Id, Days = request.Days.Select(d => new { Day = d.DayOfWeek.ToString(), d.Start, d.End }) }),
            null, ct);

        return Results.Ok(await WorkingHoursResponseAsync(db, center.Id, doctorUserId, options.Value.TimeZone, ct));
    }

    private static async Task<IResult> GetFollowUpPolicy(
        Guid doctorUserId,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (await TenantDoctorAsync(doctorUserId, guard, userLookup, ct) is not { } tenantId)
            return DoctorNotFound(httpContext);

        var days = await db.DoctorFollowUpPolicies.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.DoctorUserId == doctorUserId)
            .Select(p => (int?)p.FreeFollowUpDays)
            .FirstOrDefaultAsync(ct) ?? 0;
        return Results.Ok(new FollowUpPolicyResponse(doctorUserId, days));
    }

    private static async Task<IResult> SetFollowUpPolicy(
        Guid doctorUserId,
        SetFollowUpPolicyRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (await TenantDoctorAsync(doctorUserId, guard, userLookup, ct) is not { } tenantId)
            return DoctorNotFound(httpContext);

        var policy = await db.DoctorFollowUpPolicies.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.DoctorUserId == doctorUserId, ct);
        var before = policy?.FreeFollowUpDays ?? 0;
        if (policy is null)
        {
            policy = DoctorFollowUpPolicy.Create(tenantId, doctorUserId);
            db.DoctorFollowUpPolicies.Add(policy);
        }

        policy.Set(request.FreeFollowUpDays, currentUser.UserId!.Value, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId, tenantId, ModuleNames.HospitalBookings, nameof(DoctorFollowUpPolicy), doctorUserId.ToString(), "SetFollowUpPolicy",
            JsonSerializer.Serialize(new { FreeFollowUpDays = before }),
            JsonSerializer.Serialize(new { request.FreeFollowUpDays }),
            null, ct);

        return Results.Ok(new FollowUpPolicyResponse(doctorUserId, policy.FreeFollowUpDays));
    }

    private static async Task<IResult> GetFollowUpEligibility(
        Guid patientId,
        Guid doctorUserId,
        DateTimeOffset? at,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (await TenantDoctorAsync(doctorUserId, guard, userLookup, ct) is not { } tenantId)
            return DoctorNotFound(httpContext);

        return Results.Ok(await FollowUpRules.CheckAsync(db, tenantId, patientId, doctorUserId, (at ?? DateTimeOffset.UtcNow).ToUniversalTime(), ct));
    }

    private static async Task<IResult> GetMyFollowUpEligibility(
        Guid hospitalCenterId,
        Guid doctorUserId,
        DateTimeOffset? at,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } patientId)
            return Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));

        var tenantId = await db.HospitalCenters.AsNoTracking().Where(h => h.Id == hospitalCenterId && !h.IsDeleted).Select(h => (Guid?)h.TenantId).FirstOrDefaultAsync(ct);
        if (tenantId is null)
            return HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND");

        return Results.Ok(await FollowUpRules.CheckAsync(db, tenantId.Value, patientId, doctorUserId, (at ?? DateTimeOffset.UtcNow).ToUniversalTime(), ct));
    }

    private static async Task<IResult> ListBlocks(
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

        var query = db.ScheduleBlocks.AsNoTracking().Where(b => b.TenantId == tenantId);
        if (hospitalCenterId is { } centerId)
            query = query.Where(b => b.HospitalCenterId == null || b.HospitalCenterId == centerId);
        if (doctorUserId is { } doctorId)
            query = query.Where(b => b.DoctorUserId == null || b.DoctorUserId == doctorId);
        if (from is { } fromValue)
            query = query.Where(b => b.EndUtc > fromValue.ToUniversalTime());
        if (to is { } toValue)
            query = query.Where(b => b.StartUtc < toValue.ToUniversalTime());

        var page = await query.OrderBy(b => b.StartUtc).ThenBy(b => b.Id).ToPagedResultAsync(new OptionalPaging { PageNumber = pageNumber, PageSize = pageSize }, ct);
        return Results.Ok(PagedResult<ScheduleBlockResponse>.Create(page.Items.Select(ToResponse).ToList(), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> CreateBlock(
        CreateScheduleBlockRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || currentUser.UserId is not { } userId)
            return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");

        if (guard.IsDoctor && (request.Kind != ScheduleBlockKind.Vacation || request.DoctorUserId != userId))
            return HospitalAccessGuard.Forbidden(httpContext, "Doctors can only add their own vacations.");

        if (request.HospitalCenterId is { } centerId &&
            !await db.HospitalCenters.AsNoTracking().AnyAsync(h => h.Id == centerId && h.TenantId == tenantId && !h.IsDeleted, ct))
            return HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND");

        if (request.DoctorUserId is { } doctorId && await TenantDoctorAsync(doctorId, guard, userLookup, ct) is null)
            return DoctorNotFound(httpContext);

        var block = ScheduleBlock.Create(tenantId, request.HospitalCenterId, request.DoctorUserId, request.Kind, request.StartUtc, request.EndUtc, request.Reason, userId);
        var now = DateTimeOffset.UtcNow;

        List<Guid> withdrawnSlotIds;
        List<Guid> affectedBookingIds;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // Exclusive against slot creation (which holds the lock shared), so no slot is published into the block meanwhile.
            await ScheduleRules.LockTenantScheduleExclusiveAsync(db, tenantId, ct);

            var tenantCenters = db.HospitalCenters.AsNoTracking().Where(h => h.TenantId == tenantId).Select(h => h.Id);
            var slots = db.ScheduleSlots.Where(s => tenantCenters.Contains(s.HospitalCenterId) && !s.IsDeleted &&
                                                    s.StartAtUtc < block.EndUtc && s.EndAtUtc > block.StartUtc);
            var bookings = db.Bookings.AsNoTracking().Where(b => tenantCenters.Contains(b.HospitalCenterId) && !b.IsDeleted &&
                                                                 b.ScheduledStartUtc < block.EndUtc && b.ScheduledEndUtc > block.StartUtc &&
                                                                 (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn || b.Status == BookingStatus.PendingPayment));
            if (block.DoctorUserId is { } blockDoctor)
            {
                slots = slots.Where(s => s.DoctorUserId == blockDoctor);
                bookings = bookings.Where(b => b.DoctorUserId == blockDoctor);
            }

            if (block.HospitalCenterId is { } blockCenter)
            {
                slots = slots.Where(s => s.HospitalCenterId == blockCenter);
                bookings = bookings.Where(b => b.HospitalCenterId == blockCenter);
            }

            // Only free future slots are withdrawn; a held or booked slot stays with its patient.
            var available = await slots.Where(s => s.Status == HospitalSlotStatus.Available && s.StartAtUtc > now).ToListAsync(ct);
            foreach (var slot in available)
                slot.SoftDelete(userId.ToString());
            withdrawnSlotIds = available.Select(s => s.Id).ToList();
            affectedBookingIds = await bookings.OrderBy(b => b.ScheduledStartUtc).Select(b => b.Id).ToListAsync(ct);

            db.ScheduleBlocks.Add(block);
            if (affectedBookingIds.Count > 0)
            {
                db.AddIntegrationEvent(new ScheduleBlockConflictIntegrationEvent(
                    block.Id, tenantId, block.HospitalCenterId, block.DoctorUserId, affectedBookingIds, block.StartUtc, block.EndUtc));
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await events.FlushPendingAsync(ct);
        await auditLogService.LogAsync(
            userId, tenantId, ModuleNames.HospitalBookings, nameof(ScheduleBlock), block.Id.ToString(), "CreateScheduleBlock", null,
            JsonSerializer.Serialize(new
            {
                Kind = block.Kind.ToString(), block.HospitalCenterId, block.DoctorUserId, block.StartUtc, block.EndUtc,
                WithdrawnSlotIds = withdrawnSlotIds, AffectedBookingIds = affectedBookingIds
            }),
            block.Reason, ct);

        return Results.Created($"/api/v1/hospital-bookings/schedule-blocks/{block.Id}", new ScheduleBlockCreatedResponse(ToResponse(block), withdrawnSlotIds, affectedBookingIds));
    }

    private static async Task<IResult> DeleteBlock(
        Guid blockId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var tenantId = guard.StaffTenantId;
        var block = await db.ScheduleBlocks.FirstOrDefaultAsync(b => b.Id == blockId && b.TenantId == tenantId, ct);
        if (block is null)
            return HospitalAccessGuard.NotFound(httpContext, "The vacation or holiday could not be found.", "SCHEDULE_BLOCK_NOT_FOUND");

        if (guard.IsDoctor && block.DoctorUserId != currentUser.UserId)
            return HospitalAccessGuard.Forbidden(httpContext, "Doctors can only remove their own vacations.");

        block.SoftDelete(currentUser.UserId?.ToString());
        await db.SaveChangesAsync(ct);
        await auditLogService.LogAsync(
            currentUser.UserId, block.TenantId, ModuleNames.HospitalBookings, nameof(ScheduleBlock), block.Id.ToString(), "DeleteScheduleBlock",
            JsonSerializer.Serialize(new { Kind = block.Kind.ToString(), block.HospitalCenterId, block.DoctorUserId, block.StartUtc, block.EndUtc }),
            null, null, ct);

        return Results.NoContent();
    }

    private static async Task<(IResult? Error, HospitalCenter? Center)> LoadCenterAndDoctorAsync(
        Guid hospitalCenterId, Guid doctorUserId, HospitalAccessGuard guard, HospitalBookingsDbContext db, IUserLookupService userLookup, HttpContext httpContext, CancellationToken ct)
    {
        var center = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == hospitalCenterId && !h.IsDeleted, ct);
        if (center is null || !guard.OwnsCenter(center))
            return (HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND"), null);

        if (await TenantDoctorAsync(doctorUserId, guard, userLookup, ct) is null)
            return (DoctorNotFound(httpContext), null);

        return (null, center);
    }

    // The doctor must be an active doctor of the caller's tenant; anything else answers 404.
    private static async Task<Guid?> TenantDoctorAsync(Guid doctorUserId, HospitalAccessGuard guard, IUserLookupService userLookup, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return null;

        var doctor = await userLookup.GetUserAccountAsync(doctorUserId, ct);
        return doctor is { IsActive: true } && doctor.TenantId == tenantId && string.Equals(doctor.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase)
            ? tenantId
            : null;
    }

    private static async Task<DoctorWorkingHoursResponse> WorkingHoursResponseAsync(HospitalBookingsDbContext db, Guid centerId, Guid doctorUserId, string timeZone, CancellationToken ct)
    {
        var rows = await db.DoctorWorkingHours.AsNoTracking()
            .Where(w => w.DoctorUserId == doctorUserId && w.HospitalCenterId == centerId)
            .ToListAsync(ct);
        return new DoctorWorkingHoursResponse(
            doctorUserId,
            centerId,
            timeZone,
            rows.OrderBy(r => r.DayOfWeek).ThenBy(r => r.StartLocalTime).Select(r => new WorkingHoursDay(r.DayOfWeek, r.StartLocalTime, r.EndLocalTime)).ToList());
    }

    private static IResult DoctorNotFound(HttpContext httpContext)
        => HospitalAccessGuard.NotFound(httpContext, "Doctor could not be found in this tenant.", "DOCTOR_NOT_FOUND");

    private static ScheduleBlockResponse ToResponse(ScheduleBlock b)
        => new(b.Id, b.Kind.ToString(), b.HospitalCenterId, b.DoctorUserId, b.StartUtc, b.EndUtc, b.Reason, b.CreatedByUserId, b.CreatedAt);
}

public sealed record WorkingHoursDay(DayOfWeek DayOfWeek, TimeOnly Start, TimeOnly End);

public sealed record SetWorkingHoursRequest(Guid HospitalCenterId, IReadOnlyList<WorkingHoursDay> Days);

public sealed record DoctorWorkingHoursResponse(Guid DoctorUserId, Guid HospitalCenterId, string TimeZone, IReadOnlyList<WorkingHoursDay> Days);

public sealed record SetFollowUpPolicyRequest(int FreeFollowUpDays);

public sealed record FollowUpPolicyResponse(Guid DoctorUserId, int FreeFollowUpDays);

public sealed record CreateScheduleBlockRequest(
    ScheduleBlockKind Kind,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Reason,
    Guid? DoctorUserId = null,
    Guid? HospitalCenterId = null);

public sealed record ScheduleBlockResponse(
    Guid Id,
    string Kind,
    Guid? HospitalCenterId,
    Guid? DoctorUserId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Reason,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAtUtc);

public sealed record ScheduleBlockCreatedResponse(ScheduleBlockResponse Block, IReadOnlyList<Guid> WithdrawnSlotIds, IReadOnlyList<Guid> AffectedBookingIds);
