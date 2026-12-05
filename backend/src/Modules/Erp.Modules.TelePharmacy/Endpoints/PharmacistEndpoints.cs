using Erp.Modules.TelePharmacy.Data;
using Erp.Modules.TelePharmacy.Entities;
using Erp.Modules.TelePharmacy.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Erp.Modules.TelePharmacy.Endpoints;

public static class PharmacistEndpoints
{
    public static IEndpointRouteBuilder MapPharmacistEndpoints(this IEndpointRouteBuilder app)
    {
        MapConsultantGroup(app, "/api/telepharmacy/pharmacists", "");
        MapConsultantGroup(app, "/api/telepharmacy/consultants", "Consultant");
        return app;
    }

    private static void MapConsultantGroup(
        IEndpointRouteBuilder app,
        string prefix,
        string namePrefix)
    {
        var group = app.MapGroup(prefix);

        group.MapGet("/", GetApprovedAvailablePharmacists)
            .RequireAuthorization()
            .WithName($"{namePrefix}GetApprovedAvailablePharmacists")
            .Produces<PagedResult<PharmacistResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        group.MapGet("/me", GetMyPharmacistProfile)
            .RequireAuthorization("ClinicalStaff")
            .WithName($"{namePrefix}GetMyPharmacistProfile")
            .Produces<PharmacistResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/me/profile", UpsertMyPharmacistProfile)
            .RequireAuthorization("ClinicalStaff")
            .WithName($"{namePrefix}CreateMyPharmacistProfile")
            .Produces<PharmacistResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/me/profile", UpsertMyPharmacistProfile)
            .RequireAuthorization("ClinicalStaff")
            .WithName($"{namePrefix}UpdateMyPharmacistProfile")
            .Produces<PharmacistResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/me/availability", ToggleMyAvailability)
            .RequireAuthorization("ClinicalStaff")
            .WithName($"{namePrefix}ToggleMyAvailability")
            .Produces<PharmacistAvailabilityResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/verify", VerifyPharmacist)
            .RequireAuthorization()
            .WithName($"{namePrefix}VerifyPharmacist")
            .Produces<PharmacistResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/me/slots", CreateMySlots)
            .RequireAuthorization("ClinicalStaff")
            .WithName($"{namePrefix}CreateMySlots")
            .Produces<IReadOnlyList<AvailabilitySlotResponse>>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapDelete("/me/slots/{slotId:guid}", DeleteMySlot)
            .RequireAuthorization("ClinicalStaff")
            .WithName($"{namePrefix}DeleteMySlot")
            .Produces<DeleteSlotResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/{consultantProfileId:guid}/slots", GetConsultantSlots)
            .RequireAuthorization()
            .WithName($"{namePrefix}GetConsultantSlots")
            .Produces<PagedResult<AvailabilitySlotResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> GetApprovedAvailablePharmacists(
        [AsParameters] PagedRequest pagedRequest,
        ConsultantType? consultantType,
        PharmacistSpecialization? specialization,
        TelePharmacyDbContext db,
        IUserLookupService userLookup,
        CancellationToken ct)
    {
        var query = db.PharmacistProfiles
            .AsNoTracking()
            .Where(p => !p.IsDeleted &&
                        p.VerificationStatus == VerificationStatus.Approved &&
                        p.IsAvailableForRequests);

        if (consultantType.HasValue)
            query = query.Where(p => p.ConsultantType == consultantType.Value);

        if (specialization.HasValue)
            query = query.Where(p => p.Specialization == specialization.Value);

        query = query.OrderByDescending(p => p.VerifiedAtUtc);

        var pagedProfiles = await query.ToPagedResultAsync(pagedRequest, ct);
        var userNames = await userLookup.GetUserNamesByIdsAsync(
            pagedProfiles.Items.Select(p => p.UserId),
            ct);

        var mappedItems = pagedProfiles.Items
            .Select(p => MapProfile(p, userNames.GetValueOrDefault(p.UserId)))
            .ToList();

        return Results.Ok(PagedResult<PharmacistResponse>.Create(
            mappedItems,
            pagedProfiles.TotalCount,
            pagedProfiles.PageNumber,
            pagedProfiles.PageSize));
    }

    private static async Task<IResult> GetMyPharmacistProfile(
        ICurrentUserService currentUser,
        TelePharmacyDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.PharmacistProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "PHARMACIST_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var userNames = await userLookup.GetUserNamesByIdsAsync([profile.UserId], ct);
        return Results.Ok(MapProfile(profile, userNames.GetValueOrDefault(profile.UserId)));
    }

    private static async Task<IResult> UpsertMyPharmacistProfile(
        UpsertPharmacistProfileRequest request,
        ICurrentUserService currentUser,
        TelePharmacyDbContext db,
        IUserLookupService userLookup,
        IWebHostEnvironment environment,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.PharmacistProfiles
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        var licenseNumber = !string.IsNullOrWhiteSpace(request.LicenseNumber)
            ? request.LicenseNumber
            : request.SyndicateLicenseNumber;

        var issuingDoc = !string.IsNullOrWhiteSpace(request.IssuingAuthority)
            ? request.IssuingAuthority
            : request.LicenseDocumentUrl;

        var resolvedType = request.ConsultantType ??
            (string.Equals(currentUser.Role, "Doctor", StringComparison.OrdinalIgnoreCase)
                ? ConsultantType.Doctor
                : ConsultantType.Pharmacist);

        if (profile is null)
        {
            if (string.IsNullOrWhiteSpace(licenseNumber))
                return Results.BadRequest(ErrorResponse.BadRequest("Please provide a valid syndicate license number.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

            var licenseExists = await db.PharmacistProfiles
                .AsNoTracking()
                .AnyAsync(p => p.SyndicateLicenseNumber == licenseNumber && !p.IsDeleted, ct);

            if (licenseExists)
                return Results.Conflict(ErrorResponse.Conflict("This syndicate license number is already registered.", code: "LICENSE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

            profile = PharmacistProfile.Create(
                currentUser.UserId.Value,
                currentUser.TenantId,
                licenseNumber,
                issuingDoc,
                request.Specialization,
                request.Bio,
                request.ConsultationFee,
                resolvedType);

            if (environment.IsDevelopment())
            {
                profile.Approve();
                profile.SetAvailability(true);
            }

            db.PharmacistProfiles.Add(profile);
        }
        else
        {
            profile.UpdateDetails(
                request.Bio,
                request.ConsultationFee,
                request.Specialization,
                issuingDoc,
                request.ConsultantType);
        }

        await db.SaveChangesAsync(ct);
        var userNames = await userLookup.GetUserNamesByIdsAsync([profile.UserId], ct);
        return Results.Ok(MapProfile(profile, userNames.GetValueOrDefault(profile.UserId)));
    }

    private static async Task<IResult> ToggleMyAvailability(
        UpdateAvailabilityRequest? request,
        ICurrentUserService currentUser,
        TelePharmacyDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.PharmacistProfiles
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "PHARMACIST_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var targetAvailability = request?.IsAvailable ?? !profile.IsAvailableForRequests;

        if (targetAvailability && profile.VerificationStatus != VerificationStatus.Approved)
        {
            return Results.BadRequest(ErrorResponse.BadRequest("Only approved consultants can accept consultation requests.", code: "PHARMACIST_NOT_APPROVED", traceId: httpContext.TraceIdentifier));
        }

        profile.SetAvailability(targetAvailability);
        await db.SaveChangesAsync(ct);

        return Results.Ok(new PharmacistAvailabilityResponse(
            profile.Id,
            profile.IsAvailableForRequests,
            profile.VerificationStatus.ToString()));
    }

    private static async Task<IResult> VerifyPharmacist(
        Guid id,
        VerifyPharmacistRequest? request,
        TelePharmacyDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var profile = await db.PharmacistProfiles
            .FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "PHARMACIST_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var approve = request?.Approve ?? true;

        if (approve)
        {
            profile.Approve();
            profile.SetAvailability(true);
        }
        else
        {
            profile.Reject();
            profile.SetAvailability(false);
        }

        await db.SaveChangesAsync(ct);

        var userNames = await userLookup.GetUserNamesByIdsAsync([profile.UserId], ct);
        return Results.Ok(MapProfile(profile, userNames.GetValueOrDefault(profile.UserId)));
    }

    private static async Task<IResult> CreateMySlots(
        CreateSlotsRequest request,
        ICurrentUserService currentUser,
        TelePharmacyDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.PharmacistProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "PHARMACIST_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (profile.VerificationStatus != VerificationStatus.Approved)
            return Results.BadRequest(ErrorResponse.BadRequest("Only approved consultants can manage calendar slots.", code: "PHARMACIST_NOT_APPROVED", traceId: httpContext.TraceIdentifier));

        var start = request.StartAtUtc.ToUniversalTime();
        var end = request.EndAtUtc.ToUniversalTime();

        if (start >= end || start <= DateTimeOffset.UtcNow)
            return Results.BadRequest(ErrorResponse.BadRequest("Slots must have a valid future time range.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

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

        var existingRanges = await db.AvailabilitySlots
            .AsNoTracking()
            .Where(s => s.ConsultantProfileId == profile.Id &&
                        !s.IsDeleted &&
                        s.StartAtUtc < maxEnd &&
                        s.EndAtUtc > minStart)
            .Select(s => new { s.StartAtUtc, s.EndAtUtc })
            .ToListAsync(ct);

        var hasOverlap = candidates.Any(c => existingRanges.Any(e => e.StartAtUtc < c.End && e.EndAtUtc > c.Start));
        if (hasOverlap)
            return Results.Conflict(ErrorResponse.Conflict("One or more requested slots overlap with existing calendar slots.", code: "SLOT_OVERLAP", traceId: httpContext.TraceIdentifier));

        var slots = candidates
            .Select(c => AvailabilitySlot.Create(profile.Id, c.Start, c.End))
            .ToList();

        db.AvailabilitySlots.AddRange(slots);
        await db.SaveChangesAsync(ct);

        var response = slots.Select(MapSlot).ToList();
        return Results.Created($"/api/telepharmacy/consultants/{profile.Id}/slots", response);
    }

    private static async Task<IResult> DeleteMySlot(
        Guid slotId,
        ICurrentUserService currentUser,
        TelePharmacyDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.PharmacistProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "PHARMACIST_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var slot = await db.AvailabilitySlots
            .FirstOrDefaultAsync(s => s.Id == slotId && !s.IsDeleted, ct);

        if (slot is null)
            return Results.NotFound(ErrorResponse.NotFound("Availability slot could not be found.", code: "SLOT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (slot.ConsultantProfileId != profile.Id)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (slot.Status is SlotStatus.Held or SlotStatus.Booked)
            return Results.Conflict(ErrorResponse.Conflict("Cannot delete a slot that is currently held or booked.", code: "INVALID_STATUS_TRANSITION", traceId: httpContext.TraceIdentifier));

        slot.SoftDelete(currentUser.UserId.Value.ToString());
        await db.SaveChangesAsync(ct);

        return Results.Ok(new DeleteSlotResponse(slot.Id, true));
    }

    private static async Task<IResult> GetConsultantSlots(
        Guid consultantProfileId,
        [AsParameters] PagedRequest pagedRequest,
        DateTimeOffset? from,
        DateTimeOffset? to,
        TelePharmacyDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var exists = await db.PharmacistProfiles
            .AsNoTracking()
            .AnyAsync(p => p.Id == consultantProfileId && !p.IsDeleted, ct);

        if (!exists)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "PHARMACIST_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var minStart = from.HasValue && from.Value.ToUniversalTime() > now
            ? from.Value.ToUniversalTime()
            : now;

        var query = db.AvailabilitySlots
            .AsNoTracking()
            .Where(s => s.ConsultantProfileId == consultantProfileId &&
                        !s.IsDeleted &&
                        s.Status == SlotStatus.Available &&
                        s.StartAtUtc >= minStart);

        if (to.HasValue)
        {
            var maxEnd = to.Value.ToUniversalTime();
            query = query.Where(s => s.EndAtUtc <= maxEnd);
        }

        query = query.OrderBy(s => s.StartAtUtc);

        var result = await query
            .Select(s => new AvailabilitySlotResponse(
                s.Id,
                s.ConsultantProfileId,
                s.StartAtUtc,
                s.EndAtUtc,
                s.Status.ToString(),
                s.ConsultationId,
                s.HeldUntilUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(result);
    }

    private static PharmacistResponse MapProfile(PharmacistProfile p, string? fullName = null) => new(
        p.Id,
        p.UserId,
        p.TenantId,
        p.SyndicateLicenseNumber,
        p.LicenseDocumentUrl,
        p.VerificationStatus.ToString(),
        p.Specialization.ToString(),
        p.Bio,
        p.ConsultationFee,
        p.IsAvailableForRequests,
        p.VerifiedAtUtc,
        fullName,
        p.ConsultantType.ToString());

    private static AvailabilitySlotResponse MapSlot(AvailabilitySlot s) => new(
        s.Id,
        s.ConsultantProfileId,
        s.StartAtUtc,
        s.EndAtUtc,
        s.Status.ToString(),
        s.ConsultationId,
        s.HeldUntilUtc);

    public sealed record PharmacistResponse(
        Guid Id,
        Guid UserId,
        Guid? TenantId,
        string SyndicateLicenseNumber,
        string? LicenseDocumentUrl,
        string VerificationStatus,
        string Specialization,
        string? Bio,
        decimal ConsultationFee,
        bool IsAvailableForRequests,
        DateTime? VerifiedAtUtc,
        string? FullName = null,
        string ConsultantType = "Pharmacist");

    public sealed record PharmacistAvailabilityResponse(
        Guid PharmacistProfileId,
        bool IsAvailableForRequests,
        string VerificationStatus);

    public sealed record UpdateAvailabilityRequest(bool? IsAvailable = null);

    public sealed record UpsertPharmacistProfileRequest(
        string? LicenseNumber = null,
        string? SyndicateLicenseNumber = null,
        string? IssuingAuthority = null,
        string? LicenseDocumentUrl = null,
        PharmacistSpecialization Specialization = PharmacistSpecialization.ClinicalPharmacy,
        string? Bio = null,
        decimal ConsultationFee = 0m,
        ConsultantType? ConsultantType = null);

    public sealed record VerifyPharmacistRequest(bool Approve = true, string? Reason = null);

    public sealed record CreateSlotsRequest(
        DateTimeOffset StartAtUtc,
        DateTimeOffset EndAtUtc,
        int? SlotDurationMinutes = null);

    public sealed record AvailabilitySlotResponse(
        Guid Id,
        Guid ConsultantProfileId,
        DateTimeOffset StartAtUtc,
        DateTimeOffset EndAtUtc,
        string Status,
        Guid? ConsultationId,
        DateTimeOffset? HeldUntilUtc);

    public sealed record DeleteSlotResponse(Guid Id, bool Deleted);
}
