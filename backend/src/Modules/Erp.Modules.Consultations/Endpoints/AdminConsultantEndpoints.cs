using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Endpoints;

public static class AdminConsultantEndpoints
{
    public static IEndpointRouteBuilder MapAdminConsultantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/consultants")
            .RequireAuthorization(Policies.SuperAdmin);

        group.MapPost("/", ProvisionConsultant)
            .WithName("AdminProvisionConsultant")
            .WithSummary("Creates a consultant account and profile with its first commission rate (commissionPercent is required).")
            .WithErrorCodes("LICENSE_ALREADY_EXISTS", "EMAIL_ALREADY_EXISTS", "PHONE_ALREADY_EXISTS", "TENANT_NOT_FOUND")
            .Produces<ConsultantEndpoints.ConsultantResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/", GetConsultants)
            .WithName("AdminGetConsultants")
            .WithSummary("Consultant profiles; filter by specialization and accountStatus (subscriptionStatus is a deprecated alias).")
            .Produces<PagedResult<ConsultantEndpoints.ConsultantResponse>>(StatusCodes.Status200OK);

        group.MapPost("/{consultantId:guid}/verify", VerifyConsultant)
            .WithName("AdminVerifyConsultant")
            .WithErrorCodes("CONSULTANT_NOT_FOUND")
            .Produces<ConsultantEndpoints.ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPatch("/{consultantId:guid}/status", UpdateConsultantStatus)
            .WithName("AdminUpdateConsultantStatus")
            .WithSummary("Suspends or reactivates a consultant account; audited, and the consultant is notified (CONSULTANT_STATUS_UPDATED).")
            .WithErrorCodes("CONSULTANT_NOT_FOUND")
            .Produces<ConsultantEndpoints.ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPatch("/{consultantId:guid}/subscription", UpdateConsultantSubscription)
            .WithName("AdminUpdateConsultantSubscription")
            .WithSummary("Deprecated: consultants have no subscription. Active and Pending map to account status Active, Suspended and Expired to Suspended; the expiry is ignored.")
            .WithErrorCodes("CONSULTANT_NOT_FOUND")
            .Produces<ConsultantEndpoints.ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    // The deprecated subscription values map onto the account status: payment no longer gates consultants.
    internal static ConsultantAccountStatus MapLegacyStatus(SubscriptionStatus status)
        => status is SubscriptionStatus.Suspended or SubscriptionStatus.Expired
            ? ConsultantAccountStatus.Suspended
            : ConsultantAccountStatus.Active;

    private static async Task<IResult> ProvisionConsultant(
        ProvisionConsultantRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserProvisioningService userProvisioning,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var licenseNumber = request.SyndicateLicenseNumber.Trim();
        if (await db.ConsultantProfiles.AsNoTracking().AnyAsync(p => p.SyndicateLicenseNumber == licenseNumber && !p.IsDeleted, ct))
            return Results.Conflict(ErrorResponse.Conflict("This syndicate license number is already registered.", code: "LICENSE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        // The validator guarantees a rate: there is no default commission, so the platform never silently earns 0 %.
        var provisioned = await userProvisioning.ProvisionUserAsync(
            new ProvisionUserRequest(
                request.TenantId,
                request.Email,
                request.PhoneNumber,
                request.Password,
                request.FullName,
                Roles.Consultant,
                request.CommissionPercent,
                currentUser.UserId,
                string.IsNullOrWhiteSpace(request.Reason) ? "Initial commission rate at provisioning" : request.Reason.Trim()),
            ct);

        if (!provisioned.Success || !provisioned.UserId.HasValue)
        {
            return provisioned.Failure switch
            {
                ProvisionUserFailure.EmailAlreadyExists or ProvisionUserFailure.PhoneAlreadyExists => Results.Conflict(
                    ErrorResponse.Conflict(provisioned.ErrorMessage, code: provisioned.ErrorCode ?? "CONFLICT", traceId: httpContext.TraceIdentifier)),
                ProvisionUserFailure.TenantNotFound => Results.NotFound(
                    ErrorResponse.NotFound(provisioned.ErrorMessage, code: provisioned.ErrorCode ?? "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier)),
                _ => Results.BadRequest(
                    ErrorResponse.BadRequest(provisioned.ErrorMessage, code: provisioned.ErrorCode ?? "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier))
            };
        }

        var profile = ConsultantProfile.Create(
            provisioned.UserId.Value,
            request.TenantId,
            licenseNumber,
            request.LicenseDocumentUrl,
            request.Specialization,
            request.Bio,
            request.ConsultationFee);

        var accountStatus = request.AccountStatus ?? MapLegacyStatus(request.SubscriptionStatus);
        profile.ChangeAccountStatus(accountStatus, request.Reason, currentUser.UserId, DateTimeOffset.UtcNow);

        if (request.AutoApprove)
        {
            profile.Approve();
            profile.SetAvailability(true);
        }

        try
        {
            db.ConsultantProfiles.Add(profile);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await userProvisioning.CompensateDeleteUserAsync(provisioned.UserId.Value, ct);
            throw;
        }

        await auditLogService.LogAsync(
            currentUser.UserId,
            request.TenantId,
            ModuleNames.Consultations,
            "ConsultantProfile",
            profile.Id.ToString(),
            "CreateConsultant",
            null,
            JsonSerializer.Serialize(new
            {
                profile.UserId,
                Specialization = profile.Specialization.ToString(),
                AccountStatus = profile.AccountStatus.ToString(),
                request.CommissionPercent
            }),
            request.Reason,
            ct);

        return Results.Created(
            $"/api/admin/consultants/{profile.Id}",
            ConsultantEndpoints.MapProfile(profile, request.FullName.Trim()));
    }

    private static async Task<IResult> GetConsultants(
        [AsParameters] PagedRequest pagedRequest,
        ConsultationSpecialization? specialization,
        ConsultantAccountStatus? accountStatus,
        SubscriptionStatus? subscriptionStatus,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        CancellationToken ct)
    {
        var query = db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => !p.IsDeleted);

        if (specialization.HasValue)
            query = query.Where(p => p.Specialization == specialization.Value);

        if (accountStatus.HasValue)
            query = query.Where(p => p.AccountStatus == accountStatus.Value);
        else if (subscriptionStatus.HasValue)
        {
            // Deprecated filter: Pending no longer exists, so it matches nothing.
            if (subscriptionStatus.Value == SubscriptionStatus.Pending)
                query = query.Where(_ => false);
            else
            {
                var mapped = MapLegacyStatus(subscriptionStatus.Value);
                query = query.Where(p => p.AccountStatus == mapped);
            }
        }

        query = query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id);

        var paged = await query.ToPagedResultAsync(pagedRequest, ct);
        var userNames = await userLookup.GetUserNamesByIdsAsync(paged.Items.Select(p => p.UserId), ct);

        var items = paged.Items
            .Select(p => ConsultantEndpoints.MapProfile(p, userNames.GetValueOrDefault(p.UserId)))
            .ToList();

        return Results.Ok(PagedResult<ConsultantEndpoints.ConsultantResponse>.Create(
            items,
            paged.TotalCount,
            paged.PageNumber,
            paged.PageSize));
    }

    private static async Task<IResult> VerifyConsultant(
        Guid consultantId,
        VerifyConsultantRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var profile = await db.ConsultantProfiles
            .FirstOrDefaultAsync(p => p.Id == consultantId && !p.IsDeleted, ct);

        if (profile is null)
            return NotFound(httpContext);

        var oldJson = JsonSerializer.Serialize(new
        {
            VerificationStatus = profile.VerificationStatus.ToString(),
            profile.IsAvailableForRequests
        });

        if (request.Approve)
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

        await auditLogService.LogAsync(
            currentUser.UserId,
            profile.TenantId,
            ModuleNames.Consultations,
            "ConsultantProfile",
            profile.Id.ToString(),
            "VerifyConsultant",
            oldJson,
            JsonSerializer.Serialize(new
            {
                VerificationStatus = profile.VerificationStatus.ToString(),
                profile.IsAvailableForRequests
            }),
            request.Reason.Trim(),
            ct);

        var userNames = await userLookup.GetUserNamesByIdsAsync([profile.UserId], ct);
        return Results.Ok(ConsultantEndpoints.MapProfile(profile, userNames.GetValueOrDefault(profile.UserId)));
    }

    private static Task<IResult> UpdateConsultantStatus(
        Guid consultantId,
        UpdateConsultantStatusRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
        => ChangeStatusAsync(consultantId, request.Status, request.Reason.Trim(), currentUser, db, userLookup, auditLogService, events, httpContext, ct);

    private static Task<IResult> UpdateConsultantSubscription(
        Guid consultantId,
        UpdateConsultantSubscriptionRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
        => ChangeStatusAsync(consultantId, MapLegacyStatus(request.SubscriptionStatus), request.Reason.Trim(), currentUser, db, userLookup, auditLogService, events, httpContext, ct);

    // The status, its outbox event and (through Core's handler) the consultant's notification are one change; the audit
    // row records the old and new status with the reason. Setting the current status again changes nothing.
    private static async Task<IResult> ChangeStatusAsync(
        Guid consultantId,
        ConsultantAccountStatus status,
        string reason,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var profile = await db.ConsultantProfiles
            .FirstOrDefaultAsync(p => p.Id == consultantId && !p.IsDeleted, ct);

        if (profile is null)
            return NotFound(httpContext);

        var oldStatus = profile.AccountStatus;
        var now = DateTimeOffset.UtcNow;
        if (profile.ChangeAccountStatus(status, reason, currentUser.UserId, now))
        {
            db.AddIntegrationEvent(new ConsultantStatusChangedIntegrationEvent(
                profile.Id,
                profile.UserId,
                profile.AccountStatus.ToString(),
                reason,
                now));
            await db.SaveChangesAsync(ct);
            await events.FlushPendingAsync(ct);

            await auditLogService.LogAsync(
                currentUser.UserId,
                profile.TenantId,
                ModuleNames.Consultations,
                "ConsultantProfile",
                profile.Id.ToString(),
                "UpdateConsultantStatus",
                JsonSerializer.Serialize(new { AccountStatus = oldStatus.ToString() }),
                JsonSerializer.Serialize(new { AccountStatus = profile.AccountStatus.ToString() }),
                reason,
                ct);
        }

        var userNames = await userLookup.GetUserNamesByIdsAsync([profile.UserId], ct);
        return Results.Ok(ConsultantEndpoints.MapProfile(profile, userNames.GetValueOrDefault(profile.UserId)));
    }

    private static IResult NotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    // SubscriptionStatus and SubscriptionExpiresAtUtc are deprecated: the status maps onto AccountStatus (which wins when
    // both are sent) and the expiry is ignored. CommissionPercent is required (0 to 100).
    public sealed record ProvisionConsultantRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        string SyndicateLicenseNumber,
        ConsultationSpecialization Specialization,
        decimal ConsultationFee,
        SubscriptionStatus SubscriptionStatus = SubscriptionStatus.Active,
        DateTimeOffset? SubscriptionExpiresAtUtc = null,
        string? Bio = null,
        string? LicenseDocumentUrl = null,
        Guid? TenantId = null,
        bool AutoApprove = true,
        string? Reason = null,
        decimal? CommissionPercent = null,
        ConsultantAccountStatus? AccountStatus = null);

    public sealed record VerifyConsultantRequest(bool Approve, string Reason = "");

    public sealed record UpdateConsultantStatusRequest(ConsultantAccountStatus Status, string Reason = "");

    public sealed record UpdateConsultantSubscriptionRequest(
        SubscriptionStatus SubscriptionStatus,
        DateTimeOffset? SubscriptionExpiresAtUtc = null,
        string Reason = "");
}
