using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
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
            .WithSummary("Verified, active and available consultants as a public profile (no license, account or tenant data).")
            .Produces<PagedResult<PublicConsultantResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        group.MapGet("/me", GetMyConsultantProfile)
            .RequireAuthorization(Policies.ClinicalStaff)
            .WithName("GetMyConsultantProfile")
            .WithErrorCodes("CONSULTANT_NOT_FOUND")
            .Produces<ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/me/profile", UpsertMyConsultantProfile)
            .RequireAuthorization(Policies.ClinicalStaff)
            .WithName("CreateMyConsultantProfile")
            .WithErrorCodes("LICENSE_ALREADY_EXISTS")
            .Produces<ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/me/profile", UpsertMyConsultantProfile)
            .RequireAuthorization(Policies.ClinicalStaff)
            .WithName("UpdateMyConsultantProfile")
            .WithErrorCodes("LICENSE_ALREADY_EXISTS")
            .Produces<ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/me/availability", ToggleMyAvailability)
            .RequireAuthorization(Policies.ClinicalStaff)
            .AllowWhenModuleReadOnly()
            .WithName("ToggleMyAvailability")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "CONSULTANT_SUSPENDED", "CONSULTANT_NOT_APPROVED")
            .Produces<ConsultantAvailabilityResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/me/slots", CreateMySlots)
            .RequireAuthorization(Policies.ClinicalStaff)
            .RequireLegalAcceptance()
            .WithName("CreateMySlots")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "CONSULTANT_SUSPENDED", "CONSULTANT_NOT_APPROVED", "SLOT_OVERLAP")
            .Produces<IReadOnlyList<AvailabilitySlotResponse>>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapDelete("/me/slots/{slotId:guid}", DeleteMySlot)
            .RequireAuthorization(Policies.ClinicalStaff)
            .AllowWhenModuleReadOnly()
            .WithName("DeleteMySlot")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "SLOT_NOT_FOUND", "INVALID_STATUS_TRANSITION")
            .Produces<DeleteSlotResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/{consultantProfileId:guid}/slots", GetConsultantSlots)
            .RequireAuthorization()
            .WithName("GetConsultantSlots")
            .WithErrorCodes("CONSULTANT_NOT_FOUND")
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
        ITenantModuleAccess moduleAccess,
        CancellationToken ct)
    {
        // Consultants of a tenant whose Consultations access is not Enabled are hidden; independent ones are listed.
        var enabledTenants = (await moduleAccess.GetEnabledTenantIdsAsync(ModuleNames.Consultations, ct)).ToList();
        var query = db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => !p.IsDeleted &&
                        p.VerificationStatus == VerificationStatus.Approved &&
                        p.AccountStatus == ConsultantAccountStatus.Active &&
                        p.IsAvailableForRequests &&
                        (p.TenantId == null || enabledTenants.Contains(p.TenantId.Value)));

        if (specialization.HasValue)
            query = query.Where(p => p.Specialization == specialization.Value);

        query = query.OrderByDescending(p => p.VerifiedAtUtc).ThenBy(p => p.Id);

        var pagedProfiles = await query
            .Select(p => new { p.Id, p.UserId, p.Specialization, p.Bio, p.ConsultationFee, p.IsAvailableForRequests, p.VerifiedAtUtc })
            .ToPagedResultAsync(pagedRequest, ct);
        var userNames = await userLookup.GetUserNamesByIdsAsync(
            pagedProfiles.Items.Select(p => p.UserId),
            ct);

        // Public shape (V-19): no user, tenant, license or account fields.
        var mappedItems = pagedProfiles.Items
            .Select(p => new PublicConsultantResponse(
                p.Id,
                userNames.GetValueOrDefault(p.UserId),
                p.Specialization.ToString(),
                p.Bio,
                p.ConsultationFee,
                p.IsAvailableForRequests,
                p.VerifiedAtUtc))
            .ToList();

        return Results.Ok(PagedResult<PublicConsultantResponse>.Create(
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

        if (targetAvailability && profile.IsSuspended)
            return Suspended(httpContext);

        profile.SetAvailability(targetAvailability);
        await db.SaveChangesAsync(ct);

        return Results.Ok(new ConsultantAvailabilityResponse(
            profile.Id,
            profile.IsAvailableForRequests,
            profile.VerificationStatus.ToString()));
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

        if (profile.IsSuspended)
            return Suspended(httpContext);

        if (!profile.IsVerified)
            return Results.BadRequest(ErrorResponse.BadRequest("Only approved consultants can manage calendar slots.", code: "CONSULTANT_NOT_APPROVED", traceId: httpContext.TraceIdentifier));

        var start = request.StartAtUtc.ToUniversalTime();
        var end = request.EndAtUtc.ToUniversalTime();

        // CreateSlotsRequestValidator guarantees a future range, a valid duration, and 1 to 200 generated slots.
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

        // Overlap check and insert run under a per-consultant advisory lock, so two concurrent requests cannot both pass.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var consultantLockKey = BitConverter.ToInt64(profile.Id.ToByteArray(), 0);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({consultantLockKey})", ct);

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
        await tx.CommitAsync(ct);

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
        ICurrentUserService currentUser,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var profile = await db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => p.Id == consultantProfileId && !p.IsDeleted)
            .Select(p => new { p.UserId, p.AccountStatus, p.VerificationStatus, p.IsAvailableForRequests })
            .FirstOrDefaultAsync(ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // Other callers see an empty calendar for a consultant who cannot be booked (suspended, unverified or
        // unavailable), through the same query, so a suspension is indistinguishable from having no free slots.
        var visible = profile.UserId == currentUser.UserId ||
                      (profile.AccountStatus == ConsultantAccountStatus.Active &&
                       profile.VerificationStatus == VerificationStatus.Approved &&
                       profile.IsAvailableForRequests);

        var now = DateTimeOffset.UtcNow;
        var minStart = from.HasValue && from.Value.ToUniversalTime() > now
            ? from.Value.ToUniversalTime()
            : now;

        var query = db.AvailabilitySlots
            .AsNoTracking()
            .Where(s => visible &&
                        s.ConsultantProfileId == consultantProfileId &&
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

    internal static IResult Suspended(HttpContext httpContext)
        => Results.Json(
            ErrorResponse.Forbidden("This consultant account is suspended.", code: "CONSULTANT_SUSPENDED", traceId: httpContext.TraceIdentifier),
            statusCode: StatusCodes.Status403Forbidden);

    // SubscriptionStatus mirrors AccountStatus and SubscriptionExpiresAtUtc is always null: consultants have no
    // subscription since task 12, and both fields stay for existing clients.
    internal static ConsultantResponse MapProfile(ConsultantProfile p, string? fullName = null) => new(
        p.Id,
        p.UserId,
        p.TenantId,
        p.SyndicateLicenseNumber,
        p.LicenseDocumentUrl,
        p.VerificationStatus.ToString(),
        p.Specialization.ToString(),
        p.AccountStatus.ToString(),
        null,
        p.Bio,
        p.ConsultationFee,
        p.IsAvailableForRequests,
        p.VerifiedAtUtc,
        fullName,
        p.AccountStatus.ToString(),
        p.StatusReason,
        p.StatusChangedAtUtc);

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
        DateTimeOffset? VerifiedAtUtc,
        string? FullName = null,
        string AccountStatus = nameof(ConsultantAccountStatus.Active),
        string? StatusReason = null,
        DateTimeOffset? StatusChangedAtUtc = null);

    public sealed record PublicConsultantResponse(
        Guid Id,
        string? FullName,
        string Specialization,
        string? Bio,
        decimal ConsultationFee,
        bool IsAvailableForRequests,
        DateTimeOffset? VerifiedAtUtc);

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
