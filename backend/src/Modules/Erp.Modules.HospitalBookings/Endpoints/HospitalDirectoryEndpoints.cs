using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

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
            .RequireAuthorization(Policies.HospitalAdmin)
            .RequireLegalAcceptance()
            .WithName("CreateHospitalCenter")
            .WithErrorCodes("TENANT_NOT_FOUND", "SUBSCRIPTION_INACTIVE")
            .Produces<HospitalCenterResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapPut("/hospitals/{id:guid}/settings", UpdateHospitalSettings)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("UpdateHospitalSettings")
            .WithErrorCodes("HOSPITAL_NOT_FOUND")
            .Produces<HospitalCenterResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/hospitals/{id:guid}/departments", AddDepartment)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("AddHospitalDepartment")
            .WithErrorCodes("HOSPITAL_NOT_FOUND", "SUBSCRIPTION_INACTIVE")
            .Produces<DepartmentResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/schedules/slots", CreateScheduleSlots)
            .RequireAuthorization(Policies.HospitalSlotWrite)
            .RequireLegalAcceptance()
            .WithName("CreateHospitalScheduleSlots")
            .WithSummary("Publishes slots for a doctor; without consultationFee the fee is the doctor's examination price from the tenant's price list (PRICE_NOT_SET when there is none).")
            .WithErrorCodes("HOSPITAL_NOT_FOUND", "SUBSCRIPTION_INACTIVE", "DEPARTMENT_NOT_FOUND", "DOCTOR_NOT_FOUND", "SLOT_OVERLAP", "SLOT_BLOCKED", "SLOT_OUTSIDE_WORKING_HOURS", "PRICE_NOT_SET")
            .Produces<IReadOnlyList<ScheduleSlotResponse>>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapDelete("/schedules/slots/{slotId:guid}", DeleteScheduleSlot)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .RequireLegalAcceptance()
            .AllowWhenModuleReadOnly()
            .WithName("DeleteHospitalScheduleSlot")
            .WithErrorCodes("SLOT_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<DeleteScheduleSlotResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/schedules/slots", GetScheduleSlots)
            .RequireAuthorization()
            .WithName("GetHospitalScheduleSlots")
            .Produces<PagedResult<ScheduleSlotResponse>>(StatusCodes.Status200OK);

        group.MapPost("/schedules/slots/{slotId:guid}/hold", HoldScheduleSlot)
            .RequireAuthorization(Policies.PatientOnly)
            .RequireLegalAcceptance()
            .WithName("HoldHospitalScheduleSlot")
            .WithSummary("Holds a free slot for the signed-in patient, or for a dependent linked to the patient's account (dependentPatientId query parameter), and creates the pending booking.")
            .WithErrorCodes("SLOT_NOT_FOUND", "HOSPITAL_NOT_FOUND", "SUBSCRIPTION_INACTIVE", "MODULE_NOT_ENABLED", "SLOT_UNAVAILABLE", "HOLD_LIMIT_REACHED", PatientActor.NotLinkedCode, BookingEndpoints.PatientMergedCode)
            .Produces<ScheduleSlotResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        app.MapPatch("/api/tenant/settings", UpdateTenantSettings)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("UpdateTenantHospitalSettings")
            .Produces<HospitalCenterResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetHospitals(
        [AsParameters] PagedRequest pagedRequest,
        ICurrentUserService currentUser,
        ITenantModuleAccess moduleAccess,
        HospitalBookingsDbContext db,
        CancellationToken ct)
    {
        var query = db.HospitalCenters
            .AsNoTracking()
            .Where(h => !h.IsDeleted && h.IsActive);

        // The public directory lists only centers whose tenant can take bookings; staff still see their own centers and
        // SuperAdmin sees all.
        if (currentUser.Role != Roles.SuperAdmin)
        {
            var bookable = (await moduleAccess.GetEnabledTenantIdsAsync(ModuleNames.HospitalBookings, ct)).ToList();
            var ownTenantId = currentUser.TenantId;
            query = query.Where(h => bookable.Contains(h.TenantId) || h.TenantId == ownTenantId);
        }

        var paged = await query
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
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        ISubscriptionStatusChecker subscriptionChecker,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        Guid tenantId;
        if (guard.IsSuperAdmin)
        {
            if (request.TenantId is not { } requestedTenantId || requestedTenantId == Guid.Empty)
                return Results.BadRequest(ErrorResponse.BadRequest("TenantId is required.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));
            tenantId = requestedTenantId;
        }
        else
        {
            if (guard.StaffTenantId is not { } ownTenantId)
                return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");
            if (request.TenantId.HasValue && request.TenantId.Value != ownTenantId)
                return HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to create a hospital for another tenant.");
            tenantId = ownTenantId;
        }

        if (!await subscriptionChecker.TenantExistsAsync(tenantId, ct))
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!await subscriptionChecker.IsTenantSubscriptionActiveAsync(tenantId, ct))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Tenant subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        }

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
            ModuleNames.HospitalBookings,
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
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var center = await db.HospitalCenters.FirstOrDefaultAsync(h => h.Id == id && !h.IsDeleted, ct);
        if (center is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!guard.OwnsCenter(center))
            return HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to modify another tenant's hospital settings.");

        var oldJson = JsonSerializer.Serialize(new { center.AllowReceptionRescheduleOrSwap });
        center.SetReceptionPermission(request.AllowReceptionRescheduleOrSwap);
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            center.TenantId,
            ModuleNames.HospitalBookings,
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
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");

        HospitalCenter? targetCenter;
        if (request.HospitalCenterId.HasValue)
        {
            targetCenter = await db.HospitalCenters
                .FirstOrDefaultAsync(h => h.Id == request.HospitalCenterId.Value && !h.IsDeleted, ct);

            if (targetCenter is null)
                return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            if (!guard.OwnsCenter(targetCenter))
                return HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to modify another tenant's hospital settings.");

            var oldJson = JsonSerializer.Serialize(new { targetCenter.AllowReceptionRescheduleOrSwap });
            targetCenter.SetReceptionPermission(request.AllowReceptionRescheduleOrSwap);
            await db.SaveChangesAsync(ct);

            await auditLogService.LogAsync(
                currentUser.UserId,
                tenantId,
                ModuleNames.HospitalBookings,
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
                ModuleNames.HospitalBookings,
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
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        ISubscriptionStatusChecker subscriptionChecker,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!guard.OwnsCenter(hospital))
            return HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to modify another tenant's hospital.");

        if (!await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId, ct))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Tenant subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        }

        var department = Department.Create(id, request.Name.Trim(), request.Specialty.Trim(), request.RoomNumber);
        db.Departments.Add(department);
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            hospital.TenantId,
            ModuleNames.HospitalBookings,
            nameof(Department),
            department.Id.ToString(),
            "CreateDepartment",
            null,
            JsonSerializer.Serialize(new { department.HospitalCenterId, department.Name, department.Specialty, department.RoomNumber }),
            null,
            ct);

        return Results.Created(
            $"/api/hospital-bookings/hospitals/{id}/departments/{department.Id}",
            new DepartmentResponse(department.Id, department.HospitalCenterId, department.Name, department.Specialty, department.RoomNumber, department.IsActive));
    }

    private static async Task<IResult> CreateScheduleSlots(
        CreateScheduleSlotsRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IUserLookupService userLookup,
        ISubscriptionStatusChecker subscriptionChecker,
        IAuditLogService auditLogService,
        IPriceListReader priceLists,
        Microsoft.Extensions.Options.IOptions<HospitalBookingsOptions> hospitalOptions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var hospital = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == request.HospitalCenterId && !h.IsDeleted, ct);
        if (hospital is null)
            return Results.NotFound(ErrorResponse.NotFound("Hospital center could not be found.", code: "HOSPITAL_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!guard.OwnsCenter(hospital))
            return HospitalAccessGuard.Forbidden(httpContext, "You do not have permission to publish slots for another tenant's hospital.");

        if (guard.IsDoctor && request.DoctorUserId != currentUser.UserId)
            return HospitalAccessGuard.Forbidden(httpContext, "Doctors can only publish slots for themselves.");

        if (!await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId, ct))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Hospital subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        }

        var deptExists = await db.Departments.AsNoTracking().AnyAsync(d => d.Id == request.DepartmentId && d.HospitalCenterId == request.HospitalCenterId && !d.IsDeleted, ct);
        if (!deptExists)
            return Results.NotFound(ErrorResponse.NotFound("Department could not be found in the specified hospital.", code: "DEPARTMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var doctor = await userLookup.GetUserAccountAsync(request.DoctorUserId, ct);
        if (doctor is null ||
            !doctor.IsActive ||
            !string.Equals(doctor.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase) ||
            doctor.TenantId != hospital.TenantId)
        {
            return Results.NotFound(ErrorResponse.NotFound("Doctor could not be found in this hospital's tenant.", code: "DOCTOR_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        }

        // A slot created without a fee takes the examination price of its doctor and department from the price list; the
        // slot keeps that fee as the snapshot an online patient pays, so a later price change never alters a published slot.
        var fee = request.ConsultationFee;
        PriceQuote? listPrice = null;
        if (fee is null)
        {
            listPrice = await priceLists.GetPriceAsync(
                new PriceQuery(hospital.TenantId, hospital.Id, ChargeableServiceTypes.OutpatientExamination, DoctorUserId: request.DoctorUserId, DepartmentId: request.DepartmentId), ct);
            if (listPrice is null)
                return Results.Conflict(ErrorResponse.Conflict("No consultation fee was given and the price list has no examination price for this doctor and department.", code: "PRICE_NOT_SET", traceId: httpContext.TraceIdentifier));
            fee = listPrice.UnitPrice;
        }

        // CreateScheduleSlotsRequestValidator guarantees a future range, a valid duration, and 1 to 200 generated slots.
        var start = request.StartAtUtc.ToUniversalTime();
        var end = request.EndAtUtc.ToUniversalTime();
        var candidates = new List<(DateTimeOffset Start, DateTimeOffset End)>();
        if (request.SlotDurationMinutes is { } duration)
        {
            for (var cursor = start; cursor.AddMinutes(duration) <= end; cursor = cursor.AddMinutes(duration))
                candidates.Add((cursor, cursor.AddMinutes(duration)));
        }
        else
        {
            candidates.Add((start, end));
        }

        var minStart = candidates[0].Start;
        var maxEnd = candidates[^1].End;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Tenant schedule lock first (shared; a new vacation or holiday takes it exclusively), then the doctor's days.
        await ScheduleRules.LockTenantScheduleSharedAsync(db, hospital.TenantId, ct);
        await ScheduleConcurrency.LockDoctorDaysAsync(db, request.DoctorUserId, candidates.SelectMany(c => new[] { c.Start, c.End }), ct);

        var violation = await ScheduleRules.CheckAsync(db, hospital.TenantId, hospital.Id, request.DoctorUserId, candidates, hospitalOptions.Value.ResolveTimeZone(), ct);
        if (violation is not null)
            return Results.Conflict(ErrorResponse.Conflict(violation.Message, code: violation.Code, traceId: httpContext.TraceIdentifier));

        var walkInRanges = await db.Bookings
            .AsNoTracking()
            .Where(b => b.DoctorUserId == request.DoctorUserId &&
                        b.ScheduleSlotId == null &&
                        !b.IsDeleted &&
                        b.Status != BookingStatus.Cancelled &&
                        b.Status != BookingStatus.NoShow &&
                        b.ScheduledStartUtc < maxEnd &&
                        b.ScheduledEndUtc > minStart)
            .Select(b => new { StartAtUtc = b.ScheduledStartUtc, EndAtUtc = b.ScheduledEndUtc })
            .ToListAsync(ct);

        var existingRanges = await db.ScheduleSlots
            .AsNoTracking()
            .Where(s => s.DoctorUserId == request.DoctorUserId &&
                        !s.IsDeleted &&
                        s.StartAtUtc < maxEnd &&
                        s.EndAtUtc > minStart)
            .Select(s => new { s.StartAtUtc, s.EndAtUtc })
            .ToListAsync(ct);

        if (candidates.Any(c => existingRanges.Concat(walkInRanges).Any(e => e.StartAtUtc < c.End && e.EndAtUtc > c.Start)))
            return Results.Conflict(ErrorResponse.Conflict("One or more schedule slots overlap with existing slots or walk-in bookings.", code: "SLOT_OVERLAP", traceId: httpContext.TraceIdentifier));

        var slots = candidates
            .Select(c => PractitionerScheduleSlot.Create(
                request.HospitalCenterId,
                request.DepartmentId,
                request.DoctorUserId,
                doctor.FullName,
                request.Specialty.Trim(),
                c.Start,
                c.End,
                fee.Value,
                listPrice?.PriceListItemId,
                listPrice?.Code,
                listPrice?.Name))
            .ToList();

        db.ScheduleSlots.AddRange(slots);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            hospital.TenantId,
            ModuleNames.HospitalBookings,
            nameof(PractitionerScheduleSlot),
            slots[0].Id.ToString(),
            "CreateScheduleSlots",
            null,
            JsonSerializer.Serialize(new
            {
                SlotIds = slots.Select(sl => sl.Id),
                request.HospitalCenterId,
                request.DepartmentId,
                request.DoctorUserId,
                SlotCount = slots.Count,
                StartAtUtc = minStart,
                EndAtUtc = maxEnd,
                ConsultationFee = fee.Value,
                FeeSource = listPrice is null ? "Request" : ChargePriceSources.PriceList,
                FeePriceListItemId = listPrice?.PriceListItemId
            }),
            null,
            ct);

        return Results.Created("/api/hospital-bookings/schedules/slots", slots.Select(MapSlot).ToList());
    }

    private static async Task<IResult> DeleteScheduleSlot(
        Guid slotId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == slotId && !s.IsDeleted, ct);
        if (slot is null || !await guard.OwnsCenterAsync(slot.HospitalCenterId, ct))
            return Results.NotFound(ErrorResponse.NotFound("Schedule slot could not be found.", code: "SLOT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // A held slot carries a PendingPayment booking; deleting it would strand a payment that is about to be captured.
        if (slot.Status is HospitalSlotStatus.Booked or HospitalSlotStatus.Held)
            return Results.Conflict(ErrorResponse.Conflict("Cannot delete a slot that is currently held or booked.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        slot.SoftDelete(currentUser.UserId?.ToString());
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            currentUser.TenantId,
            ModuleNames.HospitalBookings,
            nameof(PractitionerScheduleSlot),
            slot.Id.ToString(),
            "DeleteScheduleSlot",
            JsonSerializer.Serialize(new { slot.HospitalCenterId, slot.DoctorUserId, slot.StartAtUtc, slot.EndAtUtc, Status = slot.Status.ToString() }),
            null,
            null,
            ct);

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

    // dependentPatientId: a guardian holds the slot for a dependent (a child) linked to the guardian's account.
    private static async Task<IResult> HoldScheduleSlot(
        Guid slotId,
        Guid? dependentPatientId,
        ICurrentUserService currentUser,
        PatientActor patientActor,
        HospitalBookingsDbContext db,
        ISubscriptionStatusChecker subscriptionChecker,
        ITenantModuleAccess moduleAccess,
        IUserLookupService userLookup,
        PaymentOptions paymentOptions,
        IConfiguration configuration,
        IOptions<HospitalBookingsOptions> bookingOptions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null || !currentUser.PatientId.HasValue)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        if (await patientActor.ResolveAsync(dependentPatientId, ct) is not { } patientId)
            return PatientActor.NotLinked(httpContext);
        if (await userLookup.IsPatientMergedAsync(patientId, ct))
            return BookingEndpoints.PatientMerged(httpContext);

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

        // A patient is gated by the target's tenant: holding needs that tenant's HospitalBookings access to be Enabled.
        var access = await moduleAccess.GetAccessAsync(hospital.TenantId, ModuleNames.HospitalBookings, ct);
        if (access != ModuleAccess.Enabled)
            return ModuleGate.Denied(access, httpContext);

        if (!await subscriptionChecker.IsTenantSubscriptionActiveAsync(hospital.TenantId, ct))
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

        // Per-patient advisory lock: one patient's hold, online booking and waitlist offer are counted one at a time.
        await PatientBookingLimits.LockAsync(db, patientId, ct);
        if (!await PatientBookingLimits.AllowsAsync(db, patientId, slot.DoctorUserId, slot.StartAtUtc, bookingOptions.Value.ResolveTimeZone(), null, ct))
        {
            await tx.RollbackAsync(ct);
            return BookingLimitReached(httpContext);
        }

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

        var queueNumber = await ScheduleConcurrency.NextQueueNumberAsync(db, slot.HospitalCenterId, slot.DepartmentId, slot.StartAtUtc, ct);

        var bookingNumber = $"HB-{DateTimeOffset.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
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
            paymentOptions.Currency,
            slot.StartAtUtc,
            slot.EndAtUtc,
            queueNumber);

        db.Bookings.Add(pendingBooking);
        db.BookingHistories.Add(BookingHistory.Create(
            pendingBooking.Id,
            BookingHistoryAction.Created,
            currentUser.UserId.Value,
            currentUser.Role ?? Roles.Patient,
            newSlotId: slot.Id,
            newStartUtc: slot.StartAtUtc,
            notes: $"Slot held until {heldUntilUtc:O}; awaiting payment."));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await patientActor.AuditIfDependentAsync(patientId, hospital.TenantId, DependentAuditActions.ActForDependent, nameof(HospitalBooking), pendingBooking.Id.ToString(), new { Action = "HoldSlot", SlotId = slot.Id }, ct);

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

    internal static IResult BookingLimitReached(HttpContext httpContext)
        => Results.Conflict(ErrorResponse.Conflict(
            $"You can have at most one slot per doctor per day and {PatientBookingLimits.MaxActivePerPatient} slots in total (holds and upcoming bookings). Complete or release an existing one first.",
            code: PatientBookingLimits.LimitReachedCode,
            traceId: httpContext.TraceIdentifier));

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
