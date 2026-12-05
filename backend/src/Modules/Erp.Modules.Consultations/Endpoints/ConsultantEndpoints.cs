using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Erp.Modules.Consultations.Endpoints;

public static class ConsultantEndpoints
{
    public static IEndpointRouteBuilder MapConsultantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/consultations/consultants");

        group.MapGet("/", GetApprovedAvailableConsultants)
            .RequireAuthorization()
            .WithName("GetApprovedAvailableConsultants")
            .Produces<PagedResult<ConsultantResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        group.MapGet("/me", GetMyConsultantProfile)
            .RequireAuthorization("ClinicalStaff")
            .WithName("GetMyConsultantProfile")
            .Produces<ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/me/profile", UpsertMyConsultantProfile)
            .RequireAuthorization("ClinicalStaff")
            .WithName("CreateMyConsultantProfile")
            .Produces<ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/me/profile", UpsertMyConsultantProfile)
            .RequireAuthorization("ClinicalStaff")
            .WithName("UpdateMyConsultantProfile")
            .Produces<ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/me/availability", ToggleMyAvailability)
            .RequireAuthorization("ClinicalStaff")
            .WithName("ToggleMyAvailability")
            .Produces<ConsultantAvailabilityResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/verify", VerifyConsultant)
            .RequireAuthorization()
            .WithName("VerifyConsultant")
            .Produces<ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/me/slots", CreateMySlots)
            .RequireAuthorization("ClinicalStaff")
            .WithName("CreateMySlots")
            .Produces<IReadOnlyList<AvailabilitySlotResponse>>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapDelete("/me/slots/{slotId:guid}", DeleteMySlot)
            .RequireAuthorization("ClinicalStaff")
            .WithName("DeleteMySlot")
            .Produces<DeleteSlotResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/{consultantProfileId:guid}/slots", GetConsultantSlots)
            .RequireAuthorization()
            .WithName("GetConsultantSlots")
            .Produces<PagedResult<AvailabilitySlotResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetApprovedAvailableConsultants(
        [AsParameters] PagedRequest pagedRequest,
        ConsultationSpecialization? specialization,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        CancellationToken ct)
    {
        var query = db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => !p.IsDeleted &&
                        p.VerificationStatus == VerificationStatus.Approved &&
                        p.IsAvailableForRequests);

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

        return Results.Ok(PagedResult<ConsultantResponse>.Create(
            mappedItems,
            pagedProfiles.TotalCount,
            pagedProfiles.PageNumber,
            pagedProfiles.PageSize));
    }

    private static async Task<IResult> GetMyConsultantProfile(
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var userNames = await userLookup.GetUserNamesByIdsAsync([profile.UserId], ct);
        return Results.Ok(MapProfile(profile, userNames.GetValueOrDefault(profile.UserId)));
    }

    private static async Task<IResult> UpsertMyConsultantProfile(
        UpsertConsultantProfileRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IWebHostEnvironment environment,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
        {
            if (string.IsNullOrWhiteSpace(request.SyndicateLicenseNumber))
                return Results.BadRequest(ErrorResponse.BadRequest("Please provide a valid syndicate license number.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

            var licenseExists = await db.ConsultantProfiles
                .AsNoTracking()
                .AnyAsync(p => p.SyndicateLicenseNumber == request.SyndicateLicenseNumber && !p.IsDeleted, ct);

            if (licenseExists)
                return Results.Conflict(ErrorResponse.Conflict("This syndicate license number is already registered.", code: "LICENSE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

            profile = ConsultantProfile.Create(
                currentUser.UserId.Value,
                currentUser.TenantId,
                request.SyndicateLicenseNumber,
                request.LicenseDocumentUrl,
                request.Specialization,
                request.Bio,
                request.ConsultationFee);

            if (environment.IsDevelopment())
            {
                profile.Approve();
                profile.SetAvailability(true);
            }

            db.ConsultantProfiles.Add(profile);
        }
        else
        {
            profile.UpdateDetails(
                request.Bio,
                request.ConsultationFee,
                request.Specialization,
                request.LicenseDocumentUrl);
        }

        await db.SaveChangesAsync(ct);
        var userNames = await userLookup.GetUserNamesByIdsAsync([profile.UserId], ct);
        return Results.Ok(MapProfile(profile, userNames.GetValueOrDefault(profile.UserId)));
    }

    private static async Task<IResult> ToggleMyAvailability(
        UpdateAvailabilityRequest? request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var targetAvailability = request?.IsAvailable ?? !profile.IsAvailableForRequests;

        if (targetAvailability && profile.VerificationStatus != VerificationStatus.Approved)
        {
            return Results.BadRequest(ErrorResponse.BadRequest("Only approved consultants can accept consultation requests.", code: "CONSULTANT_NOT_APPROVED", traceId: httpContext.TraceIdentifier));
        }

        if (targetAvailability && !profile.HasActiveSubscription(DateTimeOffset.UtcNow))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Consultant subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        }

        profile.SetAvailability(targetAvailability);
        await db.SaveChangesAsync(ct);

        return Results.Ok(new ConsultantAvailabilityResponse(
            profile.Id,
            profile.IsAvailableForRequests,
            profile.VerificationStatus.ToString()));
    }

    private static async Task<IResult> VerifyConsultant(
        Guid id,
        VerifyConsultantRequest? request,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var profile = await db.ConsultantProfiles
            .FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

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
        ConsultationsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!profile.HasActiveSubscription(DateTimeOffset.UtcNow))
            return Results.Json(ErrorResponse.Forbidden("Consultant subscription is inactive or expired.", code: "SUBSCRIPTION_INACTIVE", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (profile.VerificationStatus != VerificationStatus.Approved)
            return Results.BadRequest(ErrorResponse.BadRequest("Only approved consultants can manage calendar slots.", code: "CONSULTANT_NOT_APPROVED", traceId: httpContext.TraceIdentifier));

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
        return Results.Created($"/api/consultations/consultants/{profile.Id}/slots", response);
    }

    private static async Task<IResult> DeleteMySlot(
        Guid slotId,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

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
        ConsultationsDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var exists = await db.ConsultantProfiles
            .AsNoTracking()
            .AnyAsync(p => p.Id == consultantProfileId && !p.IsDeleted, ct);

        if (!exists)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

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

    internal static ConsultantResponse MapProfile(ConsultantProfile p, string? fullName = null) => new(
        p.Id,
        p.UserId,
        p.TenantId,
        p.SyndicateLicenseNumber,
        p.LicenseDocumentUrl,
        p.VerificationStatus.ToString(),
        p.Specialization.ToString(),
        p.SubscriptionStatus.ToString(),
        p.SubscriptionExpiresAtUtc,
        p.Bio,
        p.ConsultationFee,
        p.IsAvailableForRequests,
        p.VerifiedAtUtc,
        fullName);

    private static AvailabilitySlotResponse MapSlot(AvailabilitySlot s) => new(
        s.Id,
        s.ConsultantProfileId,
        s.StartAtUtc,
        s.EndAtUtc,
        s.Status.ToString(),
        s.ConsultationId,
        s.HeldUntilUtc);

    public sealed record ConsultantResponse(
        Guid Id,
        Guid UserId,
        Guid? TenantId,
        string SyndicateLicenseNumber,
        string? LicenseDocumentUrl,
        string VerificationStatus,
        string Specialization,
        string SubscriptionStatus,
        DateTimeOffset? SubscriptionExpiresAtUtc,
        string? Bio,
        decimal ConsultationFee,
        bool IsAvailableForRequests,
        DateTime? VerifiedAtUtc,
        string? FullName = null);

    public sealed record ConsultantAvailabilityResponse(
        Guid ConsultantProfileId,
        bool IsAvailableForRequests,
        string VerificationStatus);

    public sealed record UpdateAvailabilityRequest(bool? IsAvailable = null);

    public sealed record UpsertConsultantProfileRequest(
        string? SyndicateLicenseNumber = null,
        string? LicenseDocumentUrl = null,
        ConsultationSpecialization Specialization = ConsultationSpecialization.GeneralMedicine,
        string? Bio = null,
        decimal ConsultationFee = 0m);

    public sealed record VerifyConsultantRequest(bool Approve = true, string? Reason = null);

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
