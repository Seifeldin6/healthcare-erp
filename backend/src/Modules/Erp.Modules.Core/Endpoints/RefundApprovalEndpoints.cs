using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

public static class RefundApprovalEndpoints
{
    public static IEndpointRouteBuilder MapRefundApprovalEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tenant/refund-settings", GetRefundSettings)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("TenantGetRefundSettings")
            .Produces<RefundSettingsResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        app.MapPut("/api/tenant/refund-settings", UpdateRefundSettings)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("TenantUpdateRefundSettings")
            .Produces<RefundSettingsResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        app.MapPut("/api/tenant/staff/{userId:guid}/refund-code-permission", UpdateRefundCodePermission)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("TenantUpdateRefundCodePermission")
            .WithErrorCodes("USER_NOT_FOUND", "ROLE_NOT_ELIGIBLE")
            .Produces<RefundCodeIssuerResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        app.MapPost("/api/tenant/payments/{paymentId:guid}/approval-codes", IssueApprovalCode)
            .RequireAuthorization(Policies.RefundCodeIssuer)
            .RequireModule(ModuleNames.HospitalBookings)
            .AllowWhenModuleReadOnly()
            .WithName("TenantIssueRefundApprovalCode")
            .WithErrorCodes("PAYMENT_NOT_FOUND", "APPROVAL_CODE_NOT_ENABLED", "INVALID_PAYMENT_STATE")
            // The response holds the plain approval code, which is stored only as a hash.
            .WithoutIdempotency()
            .Produces<RefundApprovalCodeResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> GetRefundSettings(
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return TenantMissing(httpContext);

        var mode = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => (RefundApprovalMode?)t.RefundApprovalMode)
            .FirstOrDefaultAsync(ct);
        if (mode is null)
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        return Results.Ok(new RefundSettingsResponse(mode.Value.ToString(), await LoadIssuersAsync(db, tenantId, ct)));
    }

    private static async Task<IResult> UpdateRefundSettings(
        UpdateRefundSettingsRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return TenantMissing(httpContext);

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null)
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var oldMode = tenant.RefundApprovalMode;
        tenant.SetRefundApprovalMode(request.Mode);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenantId,
            ModuleNames.Core,
            nameof(Tenant),
            tenantId.ToString(),
            AuditActionType.UpdateRefundApprovalMode,
            JsonSerializer.Serialize(new { RefundApprovalMode = oldMode.ToString() }),
            JsonSerializer.Serialize(new { RefundApprovalMode = request.Mode.ToString() }),
            request.Reason));
        await db.SaveChangesAsync(ct);

        return Results.Ok(new RefundSettingsResponse(tenant.RefundApprovalMode.ToString(), await LoadIssuersAsync(db, tenantId, ct)));
    }

    private static async Task<IResult> UpdateRefundCodePermission(
        Guid userId,
        UpdateRefundCodePermissionRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return TenantMissing(httpContext);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct);
        if (user is null || user.TenantId != tenantId)
            return Results.NotFound(ErrorResponse.NotFound("Staff user could not be found.", code: "USER_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // Reception is the role that uses codes, so it can never issue them.
        if (user.Role is not (UserRole.Doctor or UserRole.Nurse))
            return Results.BadRequest(ErrorResponse.BadRequest("Only doctors and nurses of this tenant can be authorized to issue refund approval codes.", code: "ROLE_NOT_ELIGIBLE", traceId: httpContext.TraceIdentifier));

        var oldValue = user.CanIssueRefundApprovalCodes;
        user.SetRefundCodePermission(request.CanIssueRefundApprovalCodes);

        if (!request.CanIssueRefundApprovalCodes)
        {
            var now = DateTimeOffset.UtcNow;
            await db.RefundApprovalCodes
                .Where(c => c.IssuedByUserId == user.Id && c.UsedAtUtc == null && c.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(c => c.RevokedAtUtc, now)
                    .SetProperty(c => c.UpdatedAt, now), ct);
        }

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenantId,
            ModuleNames.Core,
            nameof(User),
            user.Id.ToString(),
            AuditActionType.UpdateRefundCodePermission,
            JsonSerializer.Serialize(new { CanIssueRefundApprovalCodes = oldValue }),
            JsonSerializer.Serialize(new { user.CanIssueRefundApprovalCodes }),
            request.Reason));
        await db.SaveChangesAsync(ct);

        return Results.Ok(new RefundCodeIssuerResponse(user.Id, user.FullName, user.Role.ToString(), user.CanIssueRefundApprovalCodes));
    }

    private static async Task<IResult> IssueApprovalCode(
        Guid paymentId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        RefundApprovalCodeService approvalCodes,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        if (currentUser.UserId is not { } userId || currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return TenantMissing(httpContext);

        var issuer = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (issuer is null || !RefundApprovalCodeService.IsAuthorizedIssuer(issuer, tenantId))
            return Results.Json(ErrorResponse.Forbidden("You are not authorized to issue refund approval codes.", code: "FORBIDDEN", traceId: traceId), statusCode: StatusCodes.Status403Forbidden);

        var mode = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.RefundApprovalMode)
            .FirstOrDefaultAsync(ct);
        if (mode != RefundApprovalMode.ReceptionWithApprovalCode)
            return Results.Conflict(ErrorResponse.Conflict("Approval codes are used only when the tenant's refund mode is ReceptionWithApprovalCode.", code: "APPROVAL_CODE_NOT_ENABLED", traceId: traceId));

        var payment = await db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId && !p.IsDeleted, ct);
        if (payment is null || payment.TenantId != tenantId || payment.ReferenceModule != ModuleNames.HospitalBookings)
            return Results.NotFound(ErrorResponse.NotFound("Payment record could not be found.", code: "PAYMENT_NOT_FOUND", traceId: traceId));

        if (payment.Status is not (PaymentStatus.RefundPending or PaymentStatus.RequiresManualReview))
            return Results.Conflict(ErrorResponse.Conflict($"Payment cannot be refunded from status '{payment.Status}'.", code: "INVALID_PAYMENT_STATE", traceId: traceId));

        var issued = await approvalCodes.IssueAsync(tenantId, new RefundApprovalTarget(RefundApprovalTargets.GatewayPayment, payment.Id), issuer, ct);
        return Results.Created(
            $"/api/tenant/payments/{paymentId}/approval-codes/{issued.CodeId}",
            new RefundApprovalCodeResponse(issued.CodeId, paymentId, issued.Code, issued.ExpiresAtUtc));
    }

    private static Task<List<RefundCodeIssuerResponse>> LoadIssuersAsync(CoreDbContext db, Guid tenantId, CancellationToken ct)
        => db.Users.AsNoTracking()
            .Where(u => u.TenantId == tenantId && !u.IsDeleted && u.CanIssueRefundApprovalCodes)
            .OrderBy(u => u.FullName)
            .Select(u => new RefundCodeIssuerResponse(u.Id, u.FullName, u.Role.ToString(), u.CanIssueRefundApprovalCodes))
            .ToListAsync(ct);

    private static IResult TenantMissing(HttpContext httpContext)
        => Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

    public sealed record UpdateRefundSettingsRequest(RefundApprovalMode Mode, string? Reason = null);

    public sealed record UpdateRefundCodePermissionRequest(bool CanIssueRefundApprovalCodes, string? Reason = null);

    public sealed record RefundCodeIssuerResponse(Guid UserId, string FullName, string Role, bool CanIssueRefundApprovalCodes);

    public sealed record RefundSettingsResponse(string RefundApprovalMode, IReadOnlyList<RefundCodeIssuerResponse> AuthorizedCodeIssuers);

    // The plain code is returned once, to the issuer only; it is never stored or logged.
    public sealed record RefundApprovalCodeResponse(Guid CodeId, Guid PaymentId, string Code, DateTimeOffset ExpiresAtUtc);
}
