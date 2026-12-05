using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using MediatR;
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
            .RequireAuthorization("SuperAdmin");

        group.MapPost("/", ProvisionConsultant)
            .WithName("AdminProvisionConsultant")
            .Produces<ConsultantEndpoints.ConsultantResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/", GetConsultants)
            .WithName("AdminGetConsultants")
            .Produces<PagedResult<ConsultantEndpoints.ConsultantResponse>>(StatusCodes.Status200OK);

        group.MapPatch("/{consultantId:guid}/subscription", UpdateConsultantSubscription)
            .WithName("AdminUpdateConsultantSubscription")
            .Produces<ConsultantEndpoints.ConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> ProvisionConsultant(
        ProvisionConsultantRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserProvisioningService userProvisioning,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.PhoneNumber) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.FullName) ||
            string.IsNullOrWhiteSpace(request.SyndicateLicenseNumber))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Email, phone number, password, full name, and syndicate license number are required.",
                code: "VALIDATION_ERROR",
                traceId: httpContext.TraceIdentifier));
        }

        if (request.ConsultationFee < 0)
            return Results.BadRequest(ErrorResponse.BadRequest("Consultation fee cannot be negative.", code: "INVALID_AMOUNT", traceId: httpContext.TraceIdentifier));

        var licenseNumber = request.SyndicateLicenseNumber.Trim();
        if (await db.ConsultantProfiles.AsNoTracking().AnyAsync(p => p.SyndicateLicenseNumber == licenseNumber && !p.IsDeleted, ct))
            return Results.Conflict(ErrorResponse.Conflict("This syndicate license number is already registered.", code: "LICENSE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var provisioned = await userProvisioning.ProvisionUserAsync(
            new ProvisionUserRequest(
                request.TenantId,
                request.Email,
                request.PhoneNumber,
                request.Password,
                request.FullName,
                "Consultant"),
            ct);

        if (!provisioned.Success || !provisioned.UserId.HasValue)
        {
            return provisioned.ErrorCode switch
            {
                "EMAIL_ALREADY_EXISTS" or "PHONE_ALREADY_EXISTS" => Results.Conflict(
                    ErrorResponse.Conflict(provisioned.ErrorMessage, code: provisioned.ErrorCode, traceId: httpContext.TraceIdentifier)),
                "TENANT_NOT_FOUND" => Results.NotFound(
                    ErrorResponse.NotFound(provisioned.ErrorMessage, code: provisioned.ErrorCode, traceId: httpContext.TraceIdentifier)),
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
            request.ConsultationFee,
            request.SubscriptionStatus,
            request.SubscriptionExpiresAtUtc);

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
            "Consultations",
            "ConsultantProfile",
            profile.Id.ToString(),
            "CreateConsultant",
            null,
            JsonSerializer.Serialize(new
            {
                profile.UserId,
                Specialization = profile.Specialization.ToString(),
                SubscriptionStatus = profile.SubscriptionStatus.ToString(),
                profile.SubscriptionExpiresAtUtc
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

        if (subscriptionStatus.HasValue)
            query = query.Where(p => p.SubscriptionStatus == subscriptionStatus.Value);

        query = query.OrderByDescending(p => p.CreatedAt);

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

    private static async Task<IResult> UpdateConsultantSubscription(
        Guid consultantId,
        UpdateConsultantSubscriptionRequest request,
        ICurrentUserService currentUser,
        ConsultationsDbContext db,
        IUserLookupService userLookup,
        IAuditLogService auditLogService,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Results.BadRequest(ErrorResponse.BadRequest("A reason is required for subscription updates.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var profile = await db.ConsultantProfiles
            .FirstOrDefaultAsync(p => p.Id == consultantId && !p.IsDeleted, ct);

        if (profile is null)
            return Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var oldJson = JsonSerializer.Serialize(new
        {
            SubscriptionStatus = profile.SubscriptionStatus.ToString(),
            profile.SubscriptionExpiresAtUtc
        });

        profile.UpdateSubscription(request.SubscriptionStatus, request.SubscriptionExpiresAtUtc);
        await db.SaveChangesAsync(ct);

        await auditLogService.LogAsync(
            currentUser.UserId,
            profile.TenantId,
            "Consultations",
            "ConsultantProfile",
            profile.Id.ToString(),
            "UpdateConsultantSubscription",
            oldJson,
            JsonSerializer.Serialize(new
            {
                SubscriptionStatus = profile.SubscriptionStatus.ToString(),
                profile.SubscriptionExpiresAtUtc
            }),
            request.Reason.Trim(),
            ct);

        await publisher.Publish(new SubscriptionStatusChangedIntegrationEvent(
            profile.UserId,
            "ConsultantProfile",
            profile.Id,
            profile.SubscriptionStatus.ToString(),
            profile.SubscriptionExpiresAtUtc,
            request.Reason.Trim(),
            DateTimeOffset.UtcNow), ct);

        var userNames = await userLookup.GetUserNamesByIdsAsync([profile.UserId], ct);
        return Results.Ok(ConsultantEndpoints.MapProfile(profile, userNames.GetValueOrDefault(profile.UserId)));
    }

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
        string? Reason = null);

    public sealed record UpdateConsultantSubscriptionRequest(
        SubscriptionStatus SubscriptionStatus,
        DateTimeOffset? SubscriptionExpiresAtUtc = null,
        string Reason = "");
}
