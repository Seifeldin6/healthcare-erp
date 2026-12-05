using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Erp.Modules.HospitalBookings.Endpoints;

public static class HospitalDirectoryEndpoints
{
    public static IEndpointRouteBuilder MapHospitalDirectoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings");

        group.MapGet("/hospitals", GetHospitals)
            .RequireAuthorization()
            .WithName("GetHospitalCenters")
            .Produces<PagedResult<HospitalCenterResponse>>(StatusCodes.Status200OK);

        group.MapPost("/hospitals", CreateHospital)
            .RequireAuthorization("HospitalAdmin")
            .WithName("CreateHospitalCenter")
            .Produces<HospitalCenterResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapPut("/hospitals/{id:guid}/settings", UpdateHospitalSettings)
            .RequireAuthorization("HospitalAdmin")
            .WithName("UpdateHospitalSettings")
            .Produces<HospitalCenterResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/hospitals/{id:guid}/departments", AddDepartment)
            .RequireAuthorization("HospitalAdmin")
            .WithName("AddHospitalDepartment")
            .Produces<DepartmentResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/schedules/slots", CreateScheduleSlots)
            .RequireAuthorization(policy => policy.RequireRole("SuperAdmin", "TenantAdmin", "Reception", "Doctor"))
            .WithName("CreateHospitalScheduleSlots")
            .Produces<IReadOnlyList<ScheduleSlotResponse>>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapDelete("/schedules/slots/{slotId:guid}", DeleteScheduleSlot)
            .RequireAuthorization("HospitalFrontDesk")
            .WithName("DeleteHospitalScheduleSlot")
            .Produces<DeleteScheduleSlotResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/schedules/slots", GetScheduleSlots)
            .RequireAuthorization()
            .WithName("GetHospitalScheduleSlots")
            .Produces<PagedResult<ScheduleSlotResponse>>(StatusCodes.Status200OK);

        group.MapPost("/schedules/slots/{slotId:guid}/hold", HoldScheduleSlot)
            .RequireAuthorization("PatientOnly")
            .WithName("HoldHospitalScheduleSlot")
            .Produces<ScheduleSlotResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        app.MapPatch("/api/tenant/settings", UpdateTenantSettings)
            .RequireAuthorization("TenantAdmin")
            .WithName("UpdateTenantHospitalSettings")
            .Produces<HospitalCenterResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetHospitals(
        [AsParameters] PagedRequest pagedRequest,
        HospitalBookingsDbContext db,
        CancellationToken ct)
    {
        var paged = await db.HospitalCenters
            .AsNoTracking()
            .Where(h => !h.IsDeleted && h.IsActive)
            .OrderBy(h => h.Name)
            .ToPagedResultAsync(pagedRequest, ct);

        var hospitalIds = paged.Items.Select(h => h.Id).ToArray();
        var departments = hospitalIds.Length == 0
            ? new Dictionary<Guid, List<DepartmentResponse>>()
            : (await db.Departments
                .AsNoTracking()
                .Where(d => hospitalIds.Contains(d.HospitalCenterId) && !d.IsDeleted && d.IsActive)
                .OrderBy(d => d.Name)
                .Select(d => new DepartmentResponse(d.Id, d.HospitalCenterId, d.Name, d.Specialty, d.RoomNumber, d.IsActive))
                .ToListAsync(ct))
                .GroupBy(d => d.HospitalCenterId)
                .ToDictionary(g => g.Key, g => g.ToList());

        var items = paged.Items
            .Select(h => MapHospital(h, departments.GetValueOrDefault(h.Id) ?? []))
            .ToList();

        return Results.Ok(PagedResult<HospitalCenterResponse>.Create(items, paged.TotalCount, paged.PageNumber, paged.PageSize));
    }

    private static async Task<IResult> CreateHospital(
        CreateHospitalCenterRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Results.BadRequest(ErrorResponse.BadRequest("Hospital or center name is required.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var isTenantAdmin = string.Equals(currentUser.Role, "TenantAdmin", StringComparison.OrdinalIgnoreCase);
        if (isTenantAdmin && (!currentUser.TenantId.HasValue || (request.TenantId.HasValue && request.TenantId.Value != currentUser.TenantId.Value)))
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to create a hospital for another tenant.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var tenantId = isTenantAdmin ? currentUser.TenantId : (request.TenantId ?? currentUser.TenantId);

        var center = HospitalCenter.Create(
            tenantId,
            request.Name.Trim(),
            request.CenterType,
            request.Address,
            request.Phone,
            request.AllowReceptionRescheduleOrSwap);

        db.HospitalCenters.Add(center);
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            center.TenantId,
            "HospitalBookings",
            "HospitalCenter",
            center.Id.ToString(),
            "Create",
            null,
            JsonSerializer.Serialize(new { center.Name, center.AllowReceptionRescheduleOrSwap }),
            null,
            ct);

        return Results.Created($"/api/hospital-bookings/hospitals/{center.Id}", MapHospital(center, []));
    }

    private static async Task<IResult> UpdateHospitalSettings(
        Guid id,
        UpdateHospitalSettingsRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var center = await db.HospitalCenters.FirstOrDefaultAsync(h => h.Id == id && !h.IsDeleted, ct);
        if (center is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (string.Equals(currentUser.Role, "TenantAdmin", StringComparison.OrdinalIgnoreCase) &&
            (!currentUser.TenantId.HasValue || center.TenantId != currentUser.TenantId.Value))
        {
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to modify another tenant's hospital settings.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        var oldJson = JsonSerializer.Serialize(new { center.AllowReceptionRescheduleOrSwap });
        center.SetReceptionPermission(request.AllowReceptionRescheduleOrSwap);
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            center.TenantId,
            "HospitalBookings",
            "HospitalCenter",
            center.Id.ToString(),
            "UpdateHospitalSettings",
            oldJson,
            JsonSerializer.Serialize(new { center.AllowReceptionRescheduleOrSwap }),
            request.Reason,
            ct);

        var departments = await db.Departments
            .AsNoTracking()
            .Where(d => d.HospitalCenterId == center.Id && !d.IsDeleted)
            .Select(d => new DepartmentResponse(d.Id, d.HospitalCenterId, d.Name, d.Specialty, d.RoomNumber, d.IsActive))
            .ToListAsync(ct);

        return Results.Ok(MapHospital(center, departments));
    }

    private static async Task<IResult> UpdateTenantSettings(
        UpdateTenantSettingsRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.TenantId.HasValue || currentUser.TenantId.Value == Guid.Empty)
            return Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var tenantId = currentUser.TenantId.Value;

        HospitalCenter? targetCenter;
        if (request.HospitalCenterId.HasValue)
        {
            targetCenter = await db.HospitalCenters
                .FirstOrDefaultAsync(h => h.Id == request.HospitalCenterId.Value && !h.IsDeleted, ct);

            if (targetCenter is null)
                return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            if (targetCenter.TenantId != tenantId)
                return Results.Json(ErrorResponse.Forbidden("You do not have permission to modify another tenant's hospital settings.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

            var oldJson = JsonSerializer.Serialize(new { targetCenter.AllowReceptionRescheduleOrSwap });
            targetCenter.SetReceptionPermission(request.AllowReceptionRescheduleOrSwap);
            await db.SaveChangesAsync(ct);

            await auditLogService.LogAsync(
                currentUser.UserId,
                tenantId,
                "HospitalBookings",
                "HospitalCenter",
                targetCenter.Id.ToString(),
                "UpdateHospitalSettings",
                oldJson,
                JsonSerializer.Serialize(new { targetCenter.AllowReceptionRescheduleOrSwap }),
                request.Reason,
                ct);
        }
        else
        {
            var tenantCenters = await db.HospitalCenters
                .Where(h => h.TenantId == tenantId && !h.IsDeleted)
                .OrderBy(h => h.CreatedAtUtc)
                .ToListAsync(ct);

            if (tenantCenters.Count == 0)
                return Results.NotFound(ErrorResponse.NotFound("No hospital center was found for this tenant.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            var oldValues = tenantCenters.Select(c => new { c.Id, c.AllowReceptionRescheduleOrSwap }).ToList();
            foreach (var center in tenantCenters)
                center.SetReceptionPermission(request.AllowReceptionRescheduleOrSwap);

            await db.SaveChangesAsync(ct);

            targetCenter = tenantCenters[0];
            await auditLogService.LogAsync(
                currentUser.UserId,
                tenantId,
                "HospitalBookings",
                "HospitalCenter",
                targetCenter.Id.ToString(),
                "UpdateHospitalSettings",
                JsonSerializer.Serialize(oldValues),
                JsonSerializer.Serialize(new { AllowReceptionRescheduleOrSwap = request.AllowReceptionRescheduleOrSwap }),
                request.Reason,
                ct);
        }

        var departments = await db.Departments
            .AsNoTracking()
            .Where(d => d.HospitalCenterId == targetCenter.Id && !d.IsDeleted)
            .Select(d => new DepartmentResponse(d.Id, d.HospitalCenterId, d.Name, d.Specialty, d.RoomNumber, d.IsActive))
            .ToListAsync(ct);

        return Results.Ok(MapHospital(targetCenter, departments));
    }

    private static async Task<IResult> AddDepartment(
        Guid id,
        CreateDepartmentRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Specialty))
            return Results.BadRequest(ErrorResponse.BadRequest("Department name and specialty are required.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (string.Equals(currentUser.Role, "TenantAdmin", StringComparison.OrdinalIgnoreCase) &&
            (!currentUser.TenantId.HasValue || hospital.TenantId != currentUser.TenantId.Value))
        {
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to modify another tenant's hospital.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        var department = Department.Create(id, request.Name.Trim(), request.Specialty.Trim(), request.RoomNumber);
        db.Departments.Add(department);
        await db.SaveChangesAsync(ct);

        return Results.Created(
            $"/api/hospital-bookings/hospitals/{id}/departments/{department.Id}",
            new DepartmentResponse(department.Id, department.HospitalCenterId, department.Name, department.Specialty, department.RoomNumber, department.IsActive));
    }

    private static async Task<IResult> CreateScheduleSlots(
        CreateScheduleSlotsRequest request,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        ISubscriptionStatusChecker subscriptionChecker,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == request.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!string.Equals(currentUser.Role, "SuperAdmin", StringComparison.OrdinalIgnoreCase) &&
            currentUser.TenantId.HasValue &&
            hospital.TenantId.HasValue &&
            hospital.TenantId.Value != currentUser.TenantId.Value)
        {
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to publish slots for another tenant's hospital.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        if (hospital.TenantId.HasValue &&
            !await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId.Value, ct))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        }

        var deptExists = await db.Departments.AsNoTracking().AnyAsync(d => d.Id == request.DepartmentId && d.HospitalCenterId == request.HospitalCenterId && !d.IsDeleted, ct);
        if (!deptExists)
            return Results.NotFound(ErrorResponse.NotFound("Department could not be found in the specified hospital.", code: "DEPARTMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (request.DoctorUserId == Guid.Empty || string.IsNullOrWhiteSpace(request.DoctorName) || string.IsNullOrWhiteSpace(request.Specialty))
            return Results.BadRequest(ErrorResponse.BadRequest("Doctor user ID, doctor name, and specialty are required.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        if (request.ConsultationFee < 0)
            return Results.BadRequest(ErrorResponse.BadRequest("Consultation fee cannot be negative.", code: "INVALID_AMOUNT", traceId: httpContext.TraceIdentifier));

        var start = request.StartAtUtc.ToUniversalTime();
        var end = request.EndAtUtc.ToUniversalTime();
        if (start >= end || start <= DateTimeOffset.UtcNow)
            return Results.BadRequest(ErrorResponse.BadRequest("Schedule slots must have a valid future time range.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var candidates = new List<(DateTimeOffset Start, DateTimeOffset End)>();
        if (request.SlotDurationMinutes.HasValue)
        {
            var duration = request.SlotDurationMinutes.Value;
            if (duration is < 5 or > 480)
                return Results.BadRequest(ErrorResponse.BadRequest("Slot duration must be between 5 and 480 minutes.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

            for (var cursor = start; cursor.AddMinutes(duration) <= end; cursor = cursor.AddMinutes(duration))
            {
                candidates.Add((cursor, cursor.AddMinutes(duration)));
                if (candidates.Count > 200)
                    return Results.BadRequest(ErrorResponse.BadRequest("Cannot generate more than 200 slots per request.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));
            }

            if (candidates.Count == 0)
                return Results.BadRequest(ErrorResponse.BadRequest("Time range is shorter than the specified slot duration.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));
        }
        else
        {
            candidates.Add((start, end));
        }

        var minStart = candidates[0].Start;
        var maxEnd = candidates[^1].End;

        var existingRanges = await db.ScheduleSlots
            .AsNoTracking()
            .Where(s => s.DoctorUserId == request.DoctorUserId &&
                        !s.IsDeleted &&
                        s.StartAtUtc < maxEnd &&
                        s.EndAtUtc > minStart)
            .Select(s => new { s.StartAtUtc, s.EndAtUtc })
            .ToListAsync(ct);

        if (candidates.Any(c => existingRanges.Any(e => e.StartAtUtc < c.End && e.EndAtUtc > c.Start)))
            return Results.Conflict(ErrorResponse.Conflict("One or more schedule slots overlap with existing slots.", code: "SLOT_OVERLAP", traceId: httpContext.TraceIdentifier));

        var slots = candidates
            .Select(c => PractitionerScheduleSlot.Create(
                request.HospitalCenterId,
                request.DepartmentId,
                request.DoctorUserId,
                request.DoctorName.Trim(),
                request.Specialty.Trim(),
                c.Start,
                c.End,
                request.ConsultationFee))
            .ToList();

        db.ScheduleSlots.AddRange(slots);
        await db.SaveChangesAsync(ct);

        return Results.Created("/api/hospital-bookings/schedules/slots", slots.Select(MapSlot).ToList());
    }

    private static async Task<IResult> DeleteScheduleSlot(
        Guid slotId,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == slotId && !s.IsDeleted, ct);
        if (slot is null)
            return Results.NotFound(ErrorResponse.NotFound("Schedule slot could not be found.", code: "SLOT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (slot.Status == HospitalSlotStatus.Booked)
            return Results.Conflict(ErrorResponse.Conflict("Cannot delete a slot that is currently booked.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        slot.SoftDelete(currentUser.UserId?.ToString());
        await db.SaveChangesAsync(ct);

        return Results.Ok(new DeleteScheduleSlotResponse(slot.Id, true));
    }

    private static async Task<IResult> GetScheduleSlots(
        [AsParameters] PagedRequest pagedRequest,
        Guid? hospitalCenterId,
        Guid? departmentId,
        Guid? doctorUserId,
        string? specialty,
        DateTimeOffset? from,
        DateTimeOffset? to,
        HospitalBookingsDbContext db,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var minStart = from.HasValue && from.Value.ToUniversalTime() > now
            ? from.Value.ToUniversalTime()
            : now;

        var query = db.ScheduleSlots
            .AsNoTracking()
            .Where(s => !s.IsDeleted &&
                        s.Status == HospitalSlotStatus.Available &&
                        s.StartAtUtc >= minStart);

        if (hospitalCenterId.HasValue)
            query = query.Where(s => s.HospitalCenterId == hospitalCenterId.Value);

        if (departmentId.HasValue)
            query = query.Where(s => s.DepartmentId == departmentId.Value);

        if (doctorUserId.HasValue)
            query = query.Where(s => s.DoctorUserId == doctorUserId.Value);

        if (!string.IsNullOrWhiteSpace(specialty))
            query = query.Where(s => EF.Functions.ILike(s.Specialty, specialty.Trim()));

        if (to.HasValue)
        {
            var maxEnd = to.Value.ToUniversalTime();
            query = query.Where(s => s.EndAtUtc <= maxEnd);
        }

        query = query.OrderBy(s => s.StartAtUtc);

        var result = await query
            .Select(s => new ScheduleSlotResponse(
                s.Id,
                s.HospitalCenterId,
                s.DepartmentId,
                s.DoctorUserId,
                s.DoctorName,
                s.Specialty,
                s.StartAtUtc,
                s.EndAtUtc,
                s.ConsultationFee,
                s.Status.ToString(),
                s.HeldUntilUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(result);
    }

    private static async Task<IResult> HoldScheduleSlot(
        Guid slotId,
        ICurrentUserService currentUser,
        HospitalBookingsDbContext db,
        ISubscriptionStatusChecker subscriptionChecker,
        IConfiguration configuration,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null || !currentUser.PatientId.HasValue)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var patientId = currentUser.PatientId.Value;
        var now = DateTimeOffset.UtcNow;

        var slot = await db.ScheduleSlots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == slotId && !s.IsDeleted, ct);

        if (slot is null)
            return Results.NotFound(ErrorResponse.NotFound("Schedule slot could not be found.", code: "SLOT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var hospital = await db.HospitalCenters
            .AsNoTracking()
            .FirstOrDefaultAsync(h => h.Id == slot.HospitalCenterId && !h.IsDeleted, ct);

        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (hospital.TenantId.HasValue &&
            !await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId.Value, ct))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        }

        if (slot.Status != HospitalSlotStatus.Available || slot.StartAtUtc <= now)
            return Results.Conflict(ErrorResponse.Conflict("The selected schedule slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));

        var holdMinutes = Math.Max(1, configuration.GetValue<int?>("HospitalBookings:SlotHoldMinutes") ?? 15);
        var heldUntilUtc = now.AddMinutes(holdMinutes);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var affected = await db.ScheduleSlots
            .Where(s => s.Id == slot.Id &&
                        s.Status == HospitalSlotStatus.Available &&
                        s.StartAtUtc > now &&
                        !s.IsDeleted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.Status, HospitalSlotStatus.Held)
                .SetProperty(s => s.HeldUntilUtc, heldUntilUtc)
                .SetProperty(s => s.HeldByPatientId, patientId)
                .SetProperty(s => s.UpdatedAt, now), ct);

        if (affected == 0)
        {
            await tx.RollbackAsync(ct);
            return Results.Conflict(ErrorResponse.Conflict("The selected schedule slot is no longer available.", code: "SLOT_UNAVAILABLE", traceId: httpContext.TraceIdentifier));
        }

        var dayStart = new DateTimeOffset(slot.StartAtUtc.UtcDateTime.Date, TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);
        var queueCount = await db.Bookings
            .AsNoTracking()
            .CountAsync(b => b.HospitalCenterId == slot.HospitalCenterId &&
                             b.DepartmentId == slot.DepartmentId &&
                             b.ScheduledStartUtc >= dayStart &&
                             b.ScheduledStartUtc < dayEnd &&
                             !b.IsDeleted, ct);

        var bookingNumber = $"HB-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        var pendingBooking = HospitalBooking.CreatePendingOnline(
            bookingNumber,
            slot.HospitalCenterId,
            slot.DepartmentId,
            slot.Id,
            patientId,
            slot.DoctorUserId,
            slot.DoctorName,
            slot.Specialty,
            BookingPriority.Normal,
            slot.ConsultationFee,
            "EGP",
            slot.StartAtUtc,
            slot.EndAtUtc,
            queueCount + 1);

        db.Bookings.Add(pendingBooking);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Results.Ok(new ScheduleSlotResponse(
            slot.Id,
            slot.HospitalCenterId,
            slot.DepartmentId,
            slot.DoctorUserId,
            slot.DoctorName,
            slot.Specialty,
            slot.StartAtUtc,
            slot.EndAtUtc,
            slot.ConsultationFee,
            HospitalSlotStatus.Held.ToString(),
            heldUntilUtc));
    }

    private static HospitalCenterResponse MapHospital(HospitalCenter h, IReadOnlyList<DepartmentResponse> departments) => new(
        h.Id,
        h.TenantId,
        h.Name,
        h.CenterType.ToString(),
        h.Address,
        h.Phone,
        h.AllowReceptionRescheduleOrSwap,
        h.IsActive,
        departments);

    private static ScheduleSlotResponse MapSlot(PractitionerScheduleSlot s) => new(
        s.Id,
        s.HospitalCenterId,
        s.DepartmentId,
        s.DoctorUserId,
        s.DoctorName,
        s.Specialty,
        s.StartAtUtc,
        s.EndAtUtc,
        s.ConsultationFee,
        s.Status.ToString(),
        s.HeldUntilUtc);
}
