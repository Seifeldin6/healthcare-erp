using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

public static class RefundEndpoints
{
    public static IEndpointRouteBuilder MapRefundEndpoints(this IEndpointRouteBuilder app)
    {
        var tenantGroup = app.MapGroup("/api/tenant/payments")
            .RequireAuthorization("TenantAdmin");

        tenantGroup.MapGet("/", GetTenantPayments)
            .WithName("TenantGetPayments")
            .Produces<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        tenantGroup.MapPost("/{paymentId:guid}/approve-refund", ApproveTenantRefund)
            .WithName("TenantApproveRefund")
            .Produces<AdminPaymentEndpoints.AdminPaymentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        var consultantGroup = app.MapGroup("/api/consultations/payments")
            .RequireAuthorization("ClinicalStaff");

        consultantGroup.MapGet("/", GetConsultantPayments)
            .WithName("ConsultantGetPayments")
            .Produces<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        consultantGroup.MapPost("/{paymentId:guid}/approve-refund", ApproveConsultantRefund)
            .WithName("ConsultantApproveRefund")
            .Produces<AdminPaymentEndpoints.AdminPaymentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> GetTenantPayments(
        [AsParameters] PagedRequest pagedRequest,
        string? status,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.TenantId.HasValue || currentUser.TenantId.Value == Guid.Empty)
            return Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var (statuses, parseError) = AdminPaymentEndpoints.ParseStatusFilter(status, httpContext.TraceIdentifier);
        if (parseError is not null)
            return parseError;

        var tenantId = currentUser.TenantId.Value;
        var query = db.Payments
            .AsNoTracking()
            .Where(p => !p.IsDeleted &&
                        p.ReferenceModule == "HospitalBookings" &&
                        p.TenantId == tenantId &&
                        statuses!.Contains(p.Status))
            .OrderByDescending(p => p.CreatedAtUtc);

        return Results.Ok(await AdminPaymentEndpoints.ProjectAndEnrichPaymentsAsync(query, pagedRequest, db, ct));
    }

    private static async Task<IResult> GetConsultantPayments(
        [AsParameters] PagedRequest pagedRequest,
        string? status,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var (statuses, parseError) = AdminPaymentEndpoints.ParseStatusFilter(status, httpContext.TraceIdentifier);
        if (parseError is not null)
            return parseError;

        var providerUserId = currentUser.UserId.Value;
        var query = db.Payments
            .AsNoTracking()
            .Where(p => !p.IsDeleted &&
                        p.ReferenceModule == "Consultations" &&
                        p.ProviderUserId == providerUserId &&
                        statuses!.Contains(p.Status))
            .OrderByDescending(p => p.CreatedAtUtc);

        return Results.Ok(await AdminPaymentEndpoints.ProjectAndEnrichPaymentsAsync(query, pagedRequest, db, ct));
    }

    private static Task<IResult> ApproveTenantRefund(
        Guid paymentId,
        ApproveRefundRequest? request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPaymentGateway paymentGateway,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.TenantId.HasValue || currentUser.TenantId.Value == Guid.Empty)
            return Task.FromResult(Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden));

        var tenantId = currentUser.TenantId.Value;
        return ExecuteAtomicRefundAsync(
            paymentId,
            request,
            payment => payment.ReferenceModule == "HospitalBookings" && payment.TenantId == tenantId,
            currentUser,
            db,
            paymentGateway,
            publisher,
            httpContext,
            ct);
    }

    private static Task<IResult> ApproveConsultantRefund(
        Guid paymentId,
        ApproveRefundRequest? request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPaymentGateway paymentGateway,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Task.FromResult(Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized));

        var userId = currentUser.UserId.Value;
        return ExecuteAtomicRefundAsync(
            paymentId,
            request,
            payment => payment.ReferenceModule == "Consultations" && payment.ProviderUserId == userId,
            currentUser,
            db,
            paymentGateway,
            publisher,
            httpContext,
            ct);
    }

    private static async Task<IResult> ExecuteAtomicRefundAsync(
        Guid paymentId,
        ApproveRefundRequest? request,
        Func<Payment, bool> ownershipGuard,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPaymentGateway paymentGateway,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var payment = await db.Payments
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId && !p.IsDeleted, ct);

        if (payment is null)
            return Results.NotFound(ErrorResponse.NotFound("Payment record could not be found.", code: "PAYMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!ownershipGuard(payment))
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to refund this payment.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (payment.Status is PaymentStatus.Refunded or PaymentStatus.Refunding)
            return Results.Conflict(ErrorResponse.Conflict("This payment has already been refunded or is currently being refunded.", code: "PAYMENT_ALREADY_REFUNDED", traceId: httpContext.TraceIdentifier));

        if (payment.Status is not (PaymentStatus.RefundPending or PaymentStatus.RequiresManualReview))
            return Results.Conflict(ErrorResponse.Conflict($"Payment cannot be refunded from status '{payment.Status}'.", code: "INVALID_PAYMENT_STATE", traceId: httpContext.TraceIdentifier));

        var priorStatus = payment.Status;
        var claimNow = DateTimeOffset.UtcNow;

        // Atomically claim the payment before invoking the external payment gateway to prevent double refunds.
        var claimed = await db.Payments
            .Where(p => p.Id == paymentId &&
                        !p.IsDeleted &&
                        (p.Status == PaymentStatus.RefundPending || p.Status == PaymentStatus.RequiresManualReview))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, PaymentStatus.Refunding)
                .SetProperty(p => p.UpdatedAt, claimNow), ct);

        if (claimed == 0)
        {
            var latestStatus = await db.Payments
                .AsNoTracking()
                .Where(p => p.Id == paymentId && !p.IsDeleted)
                .Select(p => (PaymentStatus?)p.Status)
                .FirstOrDefaultAsync(ct);

            if (latestStatus is PaymentStatus.Refunded or PaymentStatus.Refunding)
                return Results.Conflict(ErrorResponse.Conflict("This payment has already been refunded or is currently being refunded.", code: "PAYMENT_ALREADY_REFUNDED", traceId: httpContext.TraceIdentifier));

            return Results.Conflict(ErrorResponse.Conflict($"Payment cannot be refunded from status '{latestStatus}'.", code: "INVALID_PAYMENT_STATE", traceId: httpContext.TraceIdentifier));
        }

        var reason = !string.IsNullOrWhiteSpace(request?.Reason)
            ? request.Reason.Trim()
            : payment.RefundReason ?? payment.ManualReviewReason ?? "Refund approved by authorized owner";

        RefundResult gatewayResult;
        try
        {
            gatewayResult = await paymentGateway.RefundAsync(
                payment.GatewayTransactionId ?? string.Empty,
                payment.Amount,
                reason,
                ct);
        }
        catch (Exception ex)
        {
            await RevertClaimedStatusAsync(db, paymentId, priorStatus, ct);
            return Results.Conflict(ErrorResponse.Conflict(ex.Message, code: "REFUND_GATEWAY_FAILED", traceId: httpContext.TraceIdentifier));
        }

        if (!gatewayResult.Success || string.IsNullOrWhiteSpace(gatewayResult.RefundReferenceId))
        {
            await RevertClaimedStatusAsync(db, paymentId, priorStatus, ct);
            return Results.Conflict(ErrorResponse.Conflict(gatewayResult.ErrorMessage ?? "Payment gateway refund failed.", code: "REFUND_GATEWAY_FAILED", traceId: httpContext.TraceIdentifier));
        }

        var completedAt = DateTimeOffset.UtcNow;
        var approverId = currentUser.UserId.Value;

        await db.Payments
            .Where(p => p.Id == paymentId && !p.IsDeleted && p.Status == PaymentStatus.Refunding)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, PaymentStatus.Refunded)
                .SetProperty(p => p.RefundReferenceId, gatewayResult.RefundReferenceId)
                .SetProperty(p => p.RefundReason, reason)
                .SetProperty(p => p.RefundedAtUtc, completedAt)
                .SetProperty(p => p.RefundApprovedByUserId, approverId)
                .SetProperty(p => p.UpdatedAt, completedAt), ct);

        db.AuditLogs.Add(AuditLog.Create(
            approverId,
            payment.TenantId,
            "Core",
            "Payment",
            payment.Id.ToString(),
            AuditActionType.ApproveRefund,
            JsonSerializer.Serialize(new { Status = priorStatus.ToString() }),
            JsonSerializer.Serialize(new
            {
                Status = PaymentStatus.Refunded.ToString(),
                RefundReferenceId = gatewayResult.RefundReferenceId,
                RefundedAtUtc = completedAt
            }),
            reason));

        await db.SaveChangesAsync(ct);

        await publisher.Publish(new PaymentRefundedIntegrationEvent(
            payment.Id,
            payment.ReferenceModule,
            payment.ReferenceEntityId,
            gatewayResult.RefundReferenceId,
            completedAt), ct);

        var refreshed = await AdminPaymentEndpoints.ProjectAndEnrichSinglePaymentAsync(paymentId, db, ct);
        return Results.Ok(refreshed);
    }

    private static Task RevertClaimedStatusAsync(
        CoreDbContext db,
        Guid paymentId,
        PaymentStatus priorStatus,
        CancellationToken ct)
    {
        return db.Payments
            .Where(p => p.Id == paymentId && !p.IsDeleted && p.Status == PaymentStatus.Refunding)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, priorStatus)
                .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow), ct);
    }

    public sealed record ApproveRefundRequest(string? Reason = null);
}
