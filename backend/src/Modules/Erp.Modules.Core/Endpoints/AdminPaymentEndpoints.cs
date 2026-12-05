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

public static class AdminPaymentEndpoints
{
    public static IEndpointRouteBuilder MapAdminPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/payments")
            .RequireAuthorization("SuperAdmin");

        group.MapGet("/", GetPaymentsForAdmin)
            .WithName("AdminGetPayments")
            .Produces<PagedResult<AdminPaymentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        group.MapPost("/{paymentId:guid}/approve-refund", ApproveRefund)
            .WithName("AdminApproveRefund")
            .Produces<AdminPaymentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> GetPaymentsForAdmin(
        [AsParameters] PagedRequest pagedRequest,
        string? status,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        List<PaymentStatus> targetStatuses;
        if (string.IsNullOrWhiteSpace(status))
        {
            targetStatuses = [PaymentStatus.RefundPending, PaymentStatus.RequiresManualReview];
        }
        else
        {
            targetStatuses = [];
            var parts = status.Split([',', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var part in parts)
            {
                if (!Enum.TryParse<PaymentStatus>(part, true, out var parsed))
                {
                    return Results.BadRequest(ErrorResponse.BadRequest(
                        $"Invalid payment status filter '{part}'.",
                        code: "VALIDATION_ERROR",
                        traceId: httpContext.TraceIdentifier));
                }
                targetStatuses.Add(parsed);
            }
        }

        var query = db.Payments
            .AsNoTracking()
            .Where(p => !p.IsDeleted && targetStatuses.Contains(p.Status))
            .OrderByDescending(p => p.CreatedAtUtc);

        var paged = await query
            .Select(p => new AdminPaymentResponse(
                p.Id,
                p.PatientId,
                null,
                p.TenantId,
                p.ReferenceEntityId,
                p.ReferenceModule,
                p.Amount,
                p.Currency,
                p.GatewayProvider,
                p.GatewayTransactionId,
                p.Status.ToString(),
                p.RefundReferenceId,
                p.RefundReason,
                p.RefundedAtUtc,
                p.RefundApprovedByUserId,
                p.ManualReviewReason,
                p.CreatedAtUtc,
                p.PaidAtUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        if (paged.Items.Count == 0)
            return Results.Ok(paged);

        var patientIds = paged.Items.Select(i => i.PatientId).Distinct().ToArray();
        var patientNames = await (
            from p in db.Patients.AsNoTracking()
            join u in db.Users.AsNoTracking() on p.UserId equals u.Id
            where patientIds.Contains(p.Id)
            select new { p.Id, u.FullName }
        ).ToDictionaryAsync(x => x.Id, x => x.FullName, ct);

        var enriched = paged.Items
            .Select(i => i with { PatientName = patientNames.GetValueOrDefault(i.PatientId) })
            .ToList();

        return Results.Ok(PagedResult<AdminPaymentResponse>.Create(
            enriched,
            paged.TotalCount,
            paged.PageNumber,
            paged.PageSize));
    }

    private static async Task<IResult> ApproveRefund(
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
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var payment = await db.Payments
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId && !p.IsDeleted, ct);

        if (payment is null)
            return Results.NotFound(ErrorResponse.NotFound("Payment record could not be found.", code: "PAYMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (payment.Status == PaymentStatus.Refunded)
            return Results.Conflict(ErrorResponse.Conflict("This payment has already been refunded.", code: "PAYMENT_ALREADY_REFUNDED", traceId: httpContext.TraceIdentifier));

        if (payment.Status is not (PaymentStatus.RefundPending or PaymentStatus.RequiresManualReview))
            return Results.Conflict(ErrorResponse.Conflict($"Payment cannot be refunded from status '{payment.Status}'.", code: "INVALID_PAYMENT_STATE", traceId: httpContext.TraceIdentifier));

        var reason = !string.IsNullOrWhiteSpace(request?.Reason)
            ? request.Reason.Trim()
            : payment.RefundReason ?? payment.ManualReviewReason ?? "SuperAdmin approved refund";

        var gatewayResult = await paymentGateway.RefundAsync(
            payment.GatewayTransactionId ?? string.Empty,
            payment.Amount,
            reason,
            ct);

        if (!gatewayResult.Success || string.IsNullOrWhiteSpace(gatewayResult.RefundReferenceId))
            return Results.Conflict(ErrorResponse.Conflict(gatewayResult.ErrorMessage ?? "Payment gateway refund failed.", code: "REFUND_GATEWAY_FAILED", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var adminUserId = currentUser.UserId.Value;

        // Atomic conditional status guard ensures idempotency under concurrent refund approvals.
        var updatedRows = await db.Payments
            .Where(p => p.Id == paymentId &&
                        !p.IsDeleted &&
                        (p.Status == PaymentStatus.RefundPending || p.Status == PaymentStatus.RequiresManualReview))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, PaymentStatus.Refunded)
                .SetProperty(p => p.RefundReferenceId, gatewayResult.RefundReferenceId)
                .SetProperty(p => p.RefundReason, reason)
                .SetProperty(p => p.RefundedAtUtc, now)
                .SetProperty(p => p.RefundApprovedByUserId, adminUserId)
                .SetProperty(p => p.UpdatedAt, now), ct);

        if (updatedRows == 0)
            return Results.Conflict(ErrorResponse.Conflict("This payment has already been refunded.", code: "PAYMENT_ALREADY_REFUNDED", traceId: httpContext.TraceIdentifier));

        db.AuditLogs.Add(AuditLog.Create(
            adminUserId,
            payment.TenantId,
            "Core",
            "Payment",
            payment.Id.ToString(),
            AuditActionType.ApproveRefund,
            JsonSerializer.Serialize(new { Status = payment.Status.ToString() }),
            JsonSerializer.Serialize(new
            {
                Status = PaymentStatus.Refunded.ToString(),
                RefundReferenceId = gatewayResult.RefundReferenceId,
                RefundedAtUtc = now
            }),
            reason));

        await db.SaveChangesAsync(ct);

        await publisher.Publish(new PaymentRefundedIntegrationEvent(
            payment.Id,
            payment.ReferenceModule,
            payment.ReferenceEntityId,
            gatewayResult.RefundReferenceId,
            now), ct);

        var refreshed = await db.Payments
            .AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => new AdminPaymentResponse(
                p.Id,
                p.PatientId,
                null,
                p.TenantId,
                p.ReferenceEntityId,
                p.ReferenceModule,
                p.Amount,
                p.Currency,
                p.GatewayProvider,
                p.GatewayTransactionId,
                p.Status.ToString(),
                p.RefundReferenceId,
                p.RefundReason,
                p.RefundedAtUtc,
                p.RefundApprovedByUserId,
                p.ManualReviewReason,
                p.CreatedAtUtc,
                p.PaidAtUtc))
            .FirstAsync(ct);

        return Results.Ok(refreshed);
    }

    public sealed record ApproveRefundRequest(string? Reason = null);

    public sealed record AdminPaymentResponse(
        Guid Id,
        Guid PatientId,
        string? PatientName,
        Guid? TenantId,
        Guid ReferenceEntityId,
        string ReferenceModule,
        decimal Amount,
        string Currency,
        string GatewayProvider,
        string? GatewayTransactionId,
        string Status,
        string? RefundReferenceId,
        string? RefundReason,
        DateTimeOffset? RefundedAtUtc,
        Guid? RefundApprovedByUserId,
        string? ManualReviewReason,
        DateTime CreatedAtUtc,
        DateTime? PaidAtUtc);
}
