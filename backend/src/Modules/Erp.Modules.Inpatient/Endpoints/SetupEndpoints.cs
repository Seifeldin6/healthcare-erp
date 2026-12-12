using System.Globalization;
using System.Text.Json;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Inpatient.Endpoints;

// Room types, wards, rooms and beds (TenantAdmin reference data), bed status changes, and the tenant's inpatient
// settings. Setup writes are new activity, so a read-only module refuses them; bed status changes finish work already
// started and stay allowed.
public static class SetupEndpoints
{
    public static IEndpointRouteBuilder MapInpatientSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inpatient");

        group.MapGet("/room-types", ListRoomTypes).RequireAuthorization(Policies.TenantStaff)
            .WithName("ListInpatientRoomTypes").Produces<List<RoomTypeResponse>>(StatusCodes.Status200OK);
        group.MapPost("/room-types", CreateRoomType).RequireAuthorization(Policies.TenantAdmin)
            .WithName("CreateInpatientRoomType")
            .WithSummary("Adds a room type (its code is the price list code of the stay). Accepts a client-generated id.")
            .WithErrorCodes("DUPLICATE_RESOURCE", "INVALID_AMOUNT")
            .Produces<RoomTypeResponse>(StatusCodes.Status201Created).Produces<ErrorResponse>(StatusCodes.Status409Conflict);
        group.MapPut("/room-types/{roomTypeId:guid}", UpdateRoomType).RequireAuthorization(Policies.TenantAdmin)
            .WithName("UpdateInpatientRoomType").WithErrorCodes("ROOM_TYPE_NOT_FOUND", "INVALID_AMOUNT")
            .Produces<RoomTypeResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/wards", ListWards).RequireAuthorization(Policies.TenantStaff)
            .WithName("ListInpatientWards").Produces<List<WardResponse>>(StatusCodes.Status200OK);
        group.MapPost("/wards", CreateWard).RequireAuthorization(Policies.TenantAdmin)
            .WithName("CreateInpatientWard").WithSummary("Adds a ward to an active branch of the tenant. Accepts a client-generated id.")
            .WithErrorCodes("BRANCH_NOT_FOUND", "DUPLICATE_RESOURCE")
            .Produces<WardResponse>(StatusCodes.Status201Created).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);
        group.MapPut("/wards/{wardId:guid}", UpdateWard).RequireAuthorization(Policies.TenantAdmin)
            .WithName("UpdateInpatientWard").WithErrorCodes("WARD_NOT_FOUND")
            .Produces<WardResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/wards/{wardId:guid}/rooms", CreateRoom).RequireAuthorization(Policies.TenantAdmin)
            .WithName("CreateInpatientRoom").WithErrorCodes("WARD_NOT_FOUND", "ROOM_TYPE_NOT_FOUND", "DUPLICATE_RESOURCE")
            .Produces<RoomResponse>(StatusCodes.Status201Created).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);
        group.MapPost("/rooms/{roomId:guid}/beds", CreateBed).RequireAuthorization(Policies.TenantAdmin)
            .WithName("CreateInpatientBed").WithErrorCodes("ROOM_NOT_FOUND", "DUPLICATE_RESOURCE")
            .Produces<BedResponse>(StatusCodes.Status201Created).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);
        group.MapPut("/beds/{bedId:guid}", UpdateBed).RequireAuthorization(Policies.TenantAdmin)
            .WithName("UpdateInpatientBed").WithSummary("Renames or (de)activates a bed; only a free or out-of-service bed can be deactivated.")
            .WithErrorCodes("BED_NOT_FOUND", "BED_IN_USE", "CONCURRENCY_CONFLICT")
            .Produces<BedResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/beds/{bedId:guid}/mark-clean", (Guid bedId, BedStatusChangeRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
                => ChangeBedStatus(bedId, BedAction.MarkClean, request, guard, db, audit, http, ct))
            .RequireAuthorization(Policies.InpatientBedStatusWrite).AllowWhenModuleReadOnly()
            .WithName("MarkInpatientBedClean").WithErrorCodes("BED_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<BedResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);
        group.MapPost("/beds/{bedId:guid}/out-of-service", (Guid bedId, BedStatusChangeRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
                => ChangeBedStatus(bedId, BedAction.OutOfService, request, guard, db, audit, http, ct))
            .RequireAuthorization(Policies.InpatientBedStatusWrite).AllowWhenModuleReadOnly()
            .WithName("TakeInpatientBedOutOfService").WithSummary("Takes a free or uncleaned bed out of service; a reason is required (audited).")
            .WithErrorCodes("BED_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<BedResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);
        group.MapPost("/beds/{bedId:guid}/back-in-service", (Guid bedId, BedStatusChangeRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
                => ChangeBedStatus(bedId, BedAction.BackInService, request, guard, db, audit, http, ct))
            .RequireAuthorization(Policies.InpatientBedStatusWrite).AllowWhenModuleReadOnly()
            .WithName("ReturnInpatientBedToService").WithErrorCodes("BED_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<BedResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/settings", GetSettings).RequireAuthorization(Policies.TenantStaff)
            .WithName("GetInpatientSettings").Produces<InpatientSettingsResponse>(StatusCodes.Status200OK);
        group.MapPut("/settings", UpdateSettings).RequireAuthorization(Policies.TenantAdmin)
            .WithName("UpdateInpatientSettings")
            .WithSummary("Census local time, minimum charged days and the optional deposit rule for elective admissions (audited).")
            .Produces<InpatientSettingsResponse>(StatusCodes.Status200OK);

        return app;
    }

    private enum BedAction
    {
        MarkClean,
        OutOfService,
        BackInService
    }

    private static async Task<IResult> ListRoomTypes(InpatientAccessGuard guard, InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        return Results.Ok(await db.RoomTypes.AsNoTracking().Where(r => r.TenantId == tenantId).OrderBy(r => r.Code)
            .Select(r => new RoomTypeResponse(r.Id, r.Code, r.Name, r.ElectiveDepositAmount, r.IsActive)).ToListAsync(ct));
    }

    private static async Task<IResult> CreateRoomType(CreateRoomTypeRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var code = RoomType.NormalizeCode(request.Code);
        if ((request.Id is { } id && await db.RoomTypes.AnyAsync(r => r.Id == id, ct)) ||
            await db.RoomTypes.AnyAsync(r => r.TenantId == tenantId && r.Code == code, ct))
            return InpatientAccessGuard.Conflict(http, "A room type with this id or code already exists.", "DUPLICATE_RESOURCE");

        var roomType = RoomType.Create(request.Id, tenantId, code, request.Name, request.ElectiveDepositAmount, guard.UserId!.Value.ToString());
        db.RoomTypes.Add(roomType);
        await db.SaveChangesAsync(ct);
        await AuditSetupAsync(audit, guard, tenantId, nameof(RoomType), roomType.Id, new { roomType.Code, roomType.Name, roomType.ElectiveDepositAmount }, ct);
        return Results.Created($"/api/v1/inpatient/room-types/{roomType.Id}", ToResponse(roomType));
    }

    private static async Task<IResult> UpdateRoomType(Guid roomTypeId, UpdateRoomTypeRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var roomType = await db.RoomTypes.FirstOrDefaultAsync(r => r.Id == roomTypeId && r.TenantId == tenantId, ct);
        if (roomType is null)
            return InpatientAccessGuard.NotFound(http, "The room type could not be found.", "ROOM_TYPE_NOT_FOUND");
        roomType.Update(request.Name, request.ElectiveDepositAmount, request.IsActive, guard.UserId!.Value.ToString());
        await db.SaveChangesAsync(ct);
        await AuditSetupAsync(audit, guard, tenantId, nameof(RoomType), roomType.Id, new { roomType.Name, roomType.ElectiveDepositAmount, roomType.IsActive }, ct);
        return Results.Ok(ToResponse(roomType));
    }

    private static async Task<IResult> ListWards(Guid? branchId, InpatientAccessGuard guard, InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var query = db.Wards.AsNoTracking().Where(w => w.TenantId == tenantId);
        if (branchId is { } branch)
            query = query.Where(w => w.BranchId == branch);
        return Results.Ok(await query.OrderBy(w => w.Code).Select(w => ToResponse(w)).ToListAsync(ct));
    }

    private static async Task<IResult> CreateWard(CreateWardRequest request, InpatientAccessGuard guard, InpatientDbContext db, IBranchDirectory branches, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var branch = await branches.GetBranchAsync(request.BranchId, ct);
        if (branch is null || branch.TenantId != tenantId || !branch.IsActive)
            return InpatientAccessGuard.NotFound(http, "The branch could not be found.", "BRANCH_NOT_FOUND");
        var code = RoomType.NormalizeCode(request.Code);
        if ((request.Id is { } id && await db.Wards.AnyAsync(w => w.Id == id, ct)) ||
            await db.Wards.AnyAsync(w => w.TenantId == tenantId && w.BranchId == branch.Id && w.Code == code, ct))
            return InpatientAccessGuard.Conflict(http, "A ward with this id or code already exists in the branch.", "DUPLICATE_RESOURCE");

        var ward = Ward.Create(request.Id, tenantId, branch.Id, code, request.Name, request.WardType, request.GenderPolicy, guard.UserId!.Value.ToString());
        db.Wards.Add(ward);
        await db.SaveChangesAsync(ct);
        await AuditSetupAsync(audit, guard, tenantId, nameof(Ward), ward.Id, new { ward.BranchId, ward.Code, ward.Name, WardType = ward.WardType.ToString(), GenderPolicy = ward.GenderPolicy.ToString() }, ct);
        return Results.Created($"/api/v1/inpatient/wards/{ward.Id}", ToResponse(ward));
    }

    private static async Task<IResult> UpdateWard(Guid wardId, UpdateWardRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var ward = await db.Wards.FirstOrDefaultAsync(w => w.Id == wardId && w.TenantId == tenantId, ct);
        if (ward is null)
            return InpatientAccessGuard.NotFound(http, "The ward could not be found.", "WARD_NOT_FOUND");
        ward.Update(request.Name, request.WardType, request.GenderPolicy, request.IsActive, guard.UserId!.Value.ToString());
        await db.SaveChangesAsync(ct);
        await AuditSetupAsync(audit, guard, tenantId, nameof(Ward), ward.Id, new { ward.Name, WardType = ward.WardType.ToString(), GenderPolicy = ward.GenderPolicy.ToString(), ward.IsActive }, ct);
        return Results.Ok(ToResponse(ward));
    }

    private static async Task<IResult> CreateRoom(Guid wardId, CreateRoomRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        if (!await db.Wards.AnyAsync(w => w.Id == wardId && w.TenantId == tenantId, ct))
            return InpatientAccessGuard.NotFound(http, "The ward could not be found.", "WARD_NOT_FOUND");
        if (!await db.RoomTypes.AnyAsync(r => r.Id == request.RoomTypeId && r.TenantId == tenantId && r.IsActive, ct))
            return InpatientAccessGuard.NotFound(http, "The room type could not be found.", "ROOM_TYPE_NOT_FOUND");
        var code = RoomType.NormalizeCode(request.Code);
        if ((request.Id is { } id && await db.Rooms.AnyAsync(r => r.Id == id, ct)) || await db.Rooms.AnyAsync(r => r.WardId == wardId && r.Code == code, ct))
            return InpatientAccessGuard.Conflict(http, "A room with this id or code already exists in the ward.", "DUPLICATE_RESOURCE");

        var room = Room.Create(request.Id, tenantId, wardId, request.RoomTypeId, code, guard.UserId!.Value.ToString());
        db.Rooms.Add(room);
        await db.SaveChangesAsync(ct);
        await AuditSetupAsync(audit, guard, tenantId, nameof(Room), room.Id, new { room.WardId, room.RoomTypeId, room.Code }, ct);
        return Results.Created($"/api/v1/inpatient/rooms/{room.Id}", new RoomResponse(room.Id, room.WardId, room.RoomTypeId, room.Code, room.IsActive));
    }

    private static async Task<IResult> CreateBed(Guid roomId, CreateBedRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        if (!await db.Rooms.AnyAsync(r => r.Id == roomId && r.TenantId == tenantId, ct))
            return InpatientAccessGuard.NotFound(http, "The room could not be found.", "ROOM_NOT_FOUND");
        var label = request.Label.Trim();
        if ((request.Id is { } id && await db.Beds.AnyAsync(b => b.Id == id, ct)) || await db.Beds.AnyAsync(b => b.RoomId == roomId && b.Label == label, ct))
            return InpatientAccessGuard.Conflict(http, "A bed with this id or label already exists in the room.", "DUPLICATE_RESOURCE");

        var bed = Bed.Create(request.Id, tenantId, roomId, label, guard.UserId!.Value.ToString(), DateTimeOffset.UtcNow);
        db.Beds.Add(bed);
        await db.SaveChangesAsync(ct);
        await AuditSetupAsync(audit, guard, tenantId, nameof(Bed), bed.Id, new { bed.RoomId, bed.Label }, ct);
        return Results.Created($"/api/v1/inpatient/beds/{bed.Id}", ToResponse(bed));
    }

    private static async Task<IResult> UpdateBed(Guid bedId, UpdateBedRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var bed = await db.Beds.FirstOrDefaultAsync(b => b.Id == bedId && b.TenantId == tenantId, ct);
        if (bed is null)
            return InpatientAccessGuard.NotFound(http, "The bed could not be found.", "BED_NOT_FOUND");
        var actor = guard.UserId!.Value.ToString();
        bed.Rename(request.Label, actor);
        if (bed.IsActive != request.IsActive)
            bed.SetActive(request.IsActive, actor);
        await db.SaveChangesAsync(ct);
        await AuditSetupAsync(audit, guard, tenantId, nameof(Bed), bed.Id, new { bed.Label, bed.IsActive }, ct);
        return Results.Ok(ToResponse(bed));
    }

    private static async Task<IResult> ChangeBedStatus(Guid bedId, BedAction action, BedStatusChangeRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var bed = await db.Beds.FirstOrDefaultAsync(b => b.Id == bedId && b.TenantId == tenantId, ct);
        if (bed is null)
            return InpatientAccessGuard.NotFound(http, "The bed could not be found.", "BED_NOT_FOUND");
        if (action == BedAction.OutOfService && string.IsNullOrWhiteSpace(request.Reason))
            return InpatientAccessGuard.BadRequest(http, "A reason is required to take a bed out of service.", "VALIDATION_ERROR");

        var userId = guard.UserId!.Value;
        var now = DateTimeOffset.UtcNow;
        var from = bed.Status;
        var history = action switch
        {
            BedAction.MarkClean => bed.MarkClean(userId, now),
            BedAction.OutOfService => bed.TakeOutOfService(userId, request.Reason!.Trim(), now),
            _ => bed.ReturnToService(userId, now)
        };
        db.BedStatusHistory.Add(history);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Bed), bed.Id.ToString(), "ChangeBedStatus",
            JsonSerializer.Serialize(new { Status = from.ToString() }), JsonSerializer.Serialize(new { Status = bed.Status.ToString() }), request.Reason, ct);
        return Results.Ok(ToResponse(bed));
    }

    private static async Task<IResult> GetSettings(InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        return Results.Ok(ToResponse(await LoadSettingsAsync(db, tenantId, ct), options.Value));
    }

    private static async Task<IResult> UpdateSettings(UpdateInpatientSettingsRequest request, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        var settings = await db.Settings.FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (settings is null)
        {
            settings = InpatientSettings.Defaults(tenantId);
            db.Settings.Add(settings);
        }

        var before = ToResponse(settings, options.Value);
        settings.Update(TimeOnly.ParseExact(request.CensusLocalTime, "HH:mm", CultureInfo.InvariantCulture), request.MinimumChargedDays, request.RequireElectiveDeposit, guard.UserId!.Value, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        var after = ToResponse(settings, options.Value);
        await audit.LogAsync(guard.UserId, tenantId, ModuleNames.Inpatient, nameof(InpatientSettings), tenantId.ToString(), "ChangeInpatientSettings",
            JsonSerializer.Serialize(before), JsonSerializer.Serialize(after), null, ct);
        return Results.Ok(after);
    }

    public static async Task<InpatientSettings> LoadSettingsAsync(InpatientDbContext db, Guid tenantId, CancellationToken ct)
        => await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? InpatientSettings.Defaults(tenantId);

    private static Task AuditSetupAsync(IAuditLogService audit, InpatientAccessGuard guard, Guid tenantId, string entity, Guid id, object values, CancellationToken ct)
        => audit.LogAsync(guard.UserId, tenantId, ModuleNames.Inpatient, entity, id.ToString(), "ChangeInpatientSetup", null, JsonSerializer.Serialize(values), null, ct);

    private static InpatientSettingsResponse ToResponse(InpatientSettings s, InpatientOptions options)
        => new(s.CensusLocalTime.ToString("HH:mm", CultureInfo.InvariantCulture), s.MinimumChargedDays, s.RequireElectiveDeposit, options.TimeZone);

    private static RoomTypeResponse ToResponse(RoomType r) => new(r.Id, r.Code, r.Name, r.ElectiveDepositAmount, r.IsActive);

    private static WardResponse ToResponse(Ward w) => new(w.Id, w.BranchId, w.Code, w.Name, w.WardType.ToString(), w.GenderPolicy.ToString(), w.IsActive);

    public static BedResponse ToResponse(Bed b) => new(b.Id, b.RoomId, b.Label, b.Status.ToString(), b.StatusChangedAtUtc, b.ReservedForRequestId, b.CurrentAdmissionId, b.IsActive);
}
