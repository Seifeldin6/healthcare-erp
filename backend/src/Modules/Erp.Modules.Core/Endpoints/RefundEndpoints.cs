using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Payouts;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Modules.Core.Endpoints;

public static class RefundEndpoints
{
    public static IEndpointRouteBuilder MapRefundEndpoints(this IEndpointRouteBuilder app)
    {
        // Hospital booking payments belong to HospitalBookings and consultation payments to Consultations. Refunds finish
        // work that was already paid, so they stay allowed while the module is read-only.
        var tenantGroup = app.MapGroup("/api/tenant/payments").RequireModule(ModuleNames.HospitalBookings);

        tenantGroup.MapGet("/", GetTenantPayments)
            .RequireAuthorization(Policies.TenantRefundApprove)
            .WithName("TenantGetPayments")
            .Produces<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        tenantGroup.MapPost("/{paymentId:guid}/approve-refund", ApproveTenantRefund)
            .RequireAuthorization(Policies.TenantRefundApprove)
            .AllowWhenModuleReadOnly()
            .RequirePaymentGateway()
            .WithName("TenantApproveRefund")
            .WithErrorCodes("PAYMENT_NOT_FOUND", "REFUND_APPROVAL_NOT_PERMITTED", "APPROVAL_CODE_REQUIRED", "APPROVAL_CODE_LOCKED", "INVALID_APPROVAL_CODE", "PAYMENT_ALREADY_REFUNDED", "INVALID_PAYMENT_STATE", "PAYMENT_TRANSACTION_ID_MISSING", "REFUND_GATEWAY_FAILED")
            .Produces<AdminPaymentEndpoints.AdminPaymentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        // The gateway account owner records the transaction id reconciled with the gateway on a manual-review payment
        // that has none: the tenant's admin for hospital booking payments (the tenant's own gateway account).
        tenantGroup.MapPost("/{paymentId:guid}/gateway-transaction", RecordTenantGatewayTransaction)
            .RequireAuthorization(Policies.TenantAdmin)
            .AllowWhenModuleReadOnly()
            .WithName("TenantRecordGatewayTransaction")
            .WithErrorCodes("PAYMENT_NOT_FOUND", "INVALID_PAYMENT_STATE", "PAYMENT_TRANSACTION_ID_ALREADY_SET", "DUPLICATE_RESOURCE")
            .Produces<AdminPaymentEndpoints.AdminPaymentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        // Consultation payments settle in the platform's gateway account, so the platform owner reconciles them.
        app.MapPost("/api/admin/payments/{paymentId:guid}/gateway-transaction", RecordPlatformGatewayTransaction)
            .RequireAuthorization(Policies.SuperAdmin)
            .WithName("AdminRecordGatewayTransaction")
            .WithErrorCodes("PAYMENT_NOT_FOUND", "INVALID_PAYMENT_STATE", "PAYMENT_TRANSACTION_ID_ALREADY_SET", "DUPLICATE_RESOURCE")
            .Produces<AdminPaymentEndpoints.AdminPaymentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        var consultantGroup = app.MapGroup("/api/consultations/payments")
            .RequireAuthorization(Policies.ClinicalStaff)
            .RequireModule(ModuleNames.Consultations);

        consultantGroup.MapGet("/", GetConsultantPayments)
            .WithName("ConsultantGetPayments")
            .Produces<PagedResult<AdminPaymentEndpoints.AdminPaymentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        consultantGroup.MapPost("/{paymentId:guid}/approve-refund", ApproveConsultantRefund)
            .AllowWhenModuleReadOnly()
            .RequirePaymentGateway()
            .WithName("ConsultantApproveRefund")
            .WithErrorCodes("PAYMENT_NOT_FOUND", "PAYMENT_ALREADY_REFUNDED", "INVALID_PAYMENT_STATE", "PAYMENT_TRANSACTION_ID_MISSING", "REFUND_GATEWAY_FAILED")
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
                        p.ReferenceModule == ModuleNames.HospitalBookings &&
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
                        p.ReferenceModule == ModuleNames.Consultations &&
                        p.ProviderUserId == providerUserId &&
                        statuses!.Contains(p.Status))
            .OrderByDescending(p => p.CreatedAtUtc);

        return Results.Ok(await AdminPaymentEndpoints.ProjectAndEnrichPaymentsAsync(query, pagedRequest, db, ct));
    }

    private static async Task<IResult> ApproveTenantRefund(
        Guid paymentId,
        ApproveRefundRequest? request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        RefundApprovalCodeService approvalCodes,
        IConsultantMetricsReader consultationReader,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: traceId), statusCode: StatusCodes.Status401Unauthorized);

        if (!currentUser.TenantId.HasValue || currentUser.TenantId.Value == Guid.Empty)
            return Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: traceId), statusCode: StatusCodes.Status403Forbidden);

        var tenantId = currentUser.TenantId.Value;
        var isReception = IsRole(currentUser, Roles.Reception);
        var mode = RefundApprovalMode.AdminOnly;

        if (isReception)
        {
            mode = await db.Tenants
                .AsNoTracking()
                .Where(t => t.Id == tenantId)
                .Select(t => t.RefundApprovalMode)
                .FirstOrDefaultAsync(ct);

            if (mode == RefundApprovalMode.AdminOnly)
                return Results.Json(ErrorResponse.Forbidden("Refunds for this tenant can only be approved by the tenant admin.", code: "REFUND_APPROVAL_NOT_PERMITTED", traceId: traceId), statusCode: StatusCodes.Status403Forbidden);
        }

        Func<Payment, Task<IResult?>>? beforeClaim = null;
        Guid? usedCodeId = null;
        if (isReception && mode == RefundApprovalMode.ReceptionWithApprovalCode)
        {
            beforeClaim = async payment =>
            {
                var (result, codeId) = await approvalCodes.ConsumeAsync(payment, tenantId, request?.ApprovalCode, currentUser.UserId.Value, ct);
                usedCodeId = codeId;
                return result switch
                {
                    ApprovalCodeCheck.Accepted => null,
                    ApprovalCodeCheck.Missing => Results.BadRequest(ErrorResponse.BadRequest("An approval code is required to approve this refund.", code: "APPROVAL_CODE_REQUIRED", traceId: traceId)),
                    ApprovalCodeCheck.Locked => Results.Json(ErrorResponse.Forbidden("This approval code is locked after too many failed attempts. Ask for a new code.", code: "APPROVAL_CODE_LOCKED", traceId: traceId), statusCode: StatusCodes.Status403Forbidden),
                    _ => Results.Json(ErrorResponse.Forbidden("The approval code is invalid, expired, already used, or not issued for this payment.", code: "INVALID_APPROVAL_CODE", traceId: traceId), statusCode: StatusCodes.Status403Forbidden)
                };
            };
        }

        // Tenant routes refund hospital booking payments only; consultation refunds belong to the consultant.
        return await ExecuteAtomicRefundAsync(
            paymentId,
            request,
            payment => payment.TenantId == tenantId && payment.ReferenceModule == ModuleNames.HospitalBookings,
            beforeClaim,
            () => usedCodeId,
            currentUser,
            db,
            consultationReader,
            events,
            httpContext,
            ct);
    }

    private static Task<IResult> ApproveConsultantRefund(
        Guid paymentId,
        ApproveRefundRequest? request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IConsultantMetricsReader consultationReader,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Task.FromResult(Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized));

        var userId = currentUser.UserId.Value;
        return ExecuteAtomicRefundAsync(
            paymentId,
            request,
            payment => payment.ReferenceModule == ModuleNames.Consultations && payment.ProviderUserId == userId,
            null,
            () => null,
            currentUser,
            db,
            consultationReader,
            events,
            httpContext,
            ct);
    }

    private static async Task<IResult> ExecuteAtomicRefundAsync(
        Guid paymentId,
        ApproveRefundRequest? request,
        Func<Payment, bool> ownershipGuard,
        Func<Payment, Task<IResult?>>? beforeClaim,
        Func<Guid?> usedApprovalCodeId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IConsultantMetricsReader consultationReader,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        // Resolved here, after RequirePaymentGateway answered 503 when no gateway is registered.
        var paymentGateway = httpContext.RequestServices.GetRequiredService<IPaymentGateway>();

        var payment = await db.Payments
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == paymentId && !p.IsDeleted, ct);

        if (payment is null)
            return Results.NotFound(ErrorResponse.NotFound("Payment record could not be found.", code: "PAYMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!ownershipGuard(payment))
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to refund this payment.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (payment.Status is PaymentStatus.Refunded or PaymentStatus.Refunding)
            return Results.Conflict(ErrorResponse.Conflict("This payment has already been refunded or is currently being refunded.", code: "PAYMENT_ALREADY_REFUNDED", traceId: httpContext.TraceIdentifier));

        // A patient cancellation after the consultant started leaves the payment Paid; only the consultant
        // may then issue a refund, and only for a cancelled consultation.
        var allowPaid = false;
        if (payment.Status == PaymentStatus.Paid && payment.ReferenceModule == ModuleNames.Consultations)
        {
            var target = await consultationReader.GetConsultationPaymentTargetAsync(payment.ReferenceEntityId, ct);
            allowPaid = target is { IsCancelled: true };
        }

        if (payment.Status is not (PaymentStatus.RefundPending or PaymentStatus.RequiresManualReview) && !allowPaid)
            return Results.Conflict(ErrorResponse.Conflict($"Payment cannot be refunded from status '{payment.Status}'.", code: "INVALID_PAYMENT_STATE", traceId: httpContext.TraceIdentifier));

        // A gateway refunds a charge by its transaction id; without one the call can only fail (or, on a mock, falsely
        // succeed). The gateway account owner records the reconciled id first.
        if (string.IsNullOrWhiteSpace(payment.GatewayTransactionId))
            return Results.Conflict(ErrorResponse.Conflict("This payment has no gateway transaction id yet. Record the reconciled transaction id before refunding.", code: "PAYMENT_TRANSACTION_ID_MISSING", traceId: httpContext.TraceIdentifier));

        if (beforeClaim is not null)
        {
            var rejection = await beforeClaim(payment);
            if (rejection is not null)
                return rejection;
        }

        var priorStatus = payment.Status;
        var claimNow = DateTimeOffset.UtcNow;

        // Atomically claim the payment before invoking the external payment gateway to prevent double refunds.
        var claimed = await db.Payments
            .Where(p => p.Id == paymentId &&
                        !p.IsDeleted &&
                        (p.Status == PaymentStatus.RefundPending ||
                         p.Status == PaymentStatus.RequiresManualReview ||
                         (allowPaid && p.Status == PaymentStatus.Paid)))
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
            // payment.Id is the refund idempotency key: a retry after a timeout cannot refund the same payment twice.
            gatewayResult = await paymentGateway.RefundAsync(
                payment.GatewayTransactionId ?? string.Empty,
                payment.Amount,
                reason,
                payment.Id.ToString(),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await RevertClaimedStatusAsync(db, paymentId, priorStatus, CancellationToken.None);
            return Results.Conflict(ErrorResponse.Conflict(RefundGatewayFailedMessage, code: "REFUND_GATEWAY_FAILED", traceId: httpContext.TraceIdentifier));
        }

        if (!gatewayResult.Success || string.IsNullOrWhiteSpace(gatewayResult.RefundReferenceId))
        {
            await RevertClaimedStatusAsync(db, paymentId, priorStatus, ct);
            return Results.Conflict(ErrorResponse.Conflict(RefundGatewayFailedMessage, code: "REFUND_GATEWAY_FAILED", traceId: httpContext.TraceIdentifier));
        }

        var completedAt = DateTimeOffset.UtcNow;
        var approverId = currentUser.UserId.Value;

        // The Refunded status, its audit row and the event that updates the booking or consultation commit together.
        await using (var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None))
        {
            await db.Payments
                .Where(p => p.Id == paymentId && !p.IsDeleted && p.Status == PaymentStatus.Refunding)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.Status, PaymentStatus.Refunded)
                    .SetProperty(p => p.RefundReferenceId, gatewayResult.RefundReferenceId)
                    .SetProperty(p => p.RefundReason, reason)
                    .SetProperty(p => p.RefundedAtUtc, completedAt)
                    .SetProperty(p => p.RefundApprovedByUserId, approverId)
                    .SetProperty(p => p.UpdatedAt, completedAt), CancellationToken.None);

            db.AuditLogs.Add(AuditLog.Create(
                approverId,
                payment.TenantId,
                ModuleNames.Core,
                "Payment",
                payment.Id.ToString(),
                AuditActionType.ApproveRefund,
                JsonSerializer.Serialize(new { Status = priorStatus.ToString() }),
                JsonSerializer.Serialize(new
                {
                    Status = PaymentStatus.Refunded.ToString(),
                    RefundReferenceId = gatewayResult.RefundReferenceId,
                    RefundedAtUtc = completedAt,
                    ApprovedByRole = currentUser.Role,
                    ApprovalCodeId = usedApprovalCodeId()
                }),
                reason));

            db.AddIntegrationEvent(new PaymentRefundedIntegrationEvent(
                payment.Id,
                payment.ReferenceModule,
                payment.ReferenceEntityId,
                gatewayResult.RefundReferenceId,
                completedAt));

            // A refunded consultation payment reverses the consultant's earning and the platform commission, even after
            // a payout (the balance then goes negative and the next payout nets it).
            if (payment.ReferenceModule == ModuleNames.Consultations)
                await ConsultantLedger.RecordRefundAsync(db, payment.Id, completedAt, CancellationToken.None);

            await db.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }

        await events.FlushPendingAsync(ct);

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

    private const string RefundGatewayFailedMessage = "The payment gateway could not process the refund. Please try again later.";

    private static bool IsRole(ICurrentUserService currentUser, string role)
        => string.Equals(currentUser.Role, role, StringComparison.OrdinalIgnoreCase);

    public sealed record ApproveRefundRequest(string? Reason = null, string? ApprovalCode = null);

    public sealed record RecordGatewayTransactionRequest(string GatewayTransactionId, string Reason);

    private static Task<IResult> RecordTenantGatewayTransaction(
        Guid paymentId,
        RecordGatewayTransactionRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.TenantId.HasValue || currentUser.TenantId.Value == Guid.Empty)
            return Task.FromResult(Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden));

        var tenantId = currentUser.TenantId.Value;
        return RecordGatewayTransactionAsync(paymentId, request,
            p => p.ReferenceModule == ModuleNames.HospitalBookings && p.TenantId == tenantId,
            currentUser, db, httpContext, ct);
    }

    private static Task<IResult> RecordPlatformGatewayTransaction(
        Guid paymentId,
        RecordGatewayTransactionRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
        => RecordGatewayTransactionAsync(paymentId, request, p => p.ReferenceModule == ModuleNames.Consultations, currentUser, db, httpContext, ct);

    private static async Task<IResult> RecordGatewayTransactionAsync(
        Guid paymentId,
        RecordGatewayTransactionRequest request,
        System.Linq.Expressions.Expression<Func<Payment, bool>> scope,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: traceId), statusCode: StatusCodes.Status401Unauthorized);

        // Out of scope reads as not found, so another tenant's payment ids cannot be probed.
        var payment = await db.Payments.AsNoTracking()
            .Where(p => p.Id == paymentId && !p.IsDeleted)
            .Where(scope)
            .Select(p => new { p.Id, p.TenantId, p.Status, p.GatewayTransactionId })
            .FirstOrDefaultAsync(ct);
        if (payment is null)
            return Results.NotFound(ErrorResponse.NotFound("Payment record could not be found.", code: "PAYMENT_NOT_FOUND", traceId: traceId));

        if (payment.GatewayTransactionId is not null)
            return Results.Conflict(ErrorResponse.Conflict("This payment already has a gateway transaction id.", code: "PAYMENT_TRANSACTION_ID_ALREADY_SET", traceId: traceId));

        if (payment.Status != PaymentStatus.RequiresManualReview)
            return Results.Conflict(ErrorResponse.Conflict($"A transaction id can be recorded only on a payment in manual review (current: {payment.Status}).", code: "INVALID_PAYMENT_STATE", traceId: traceId));

        var transactionId = request.GatewayTransactionId.Trim();
        var now = DateTimeOffset.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        int updated;
        try
        {
            updated = await db.Payments
                .Where(p => p.Id == paymentId && p.Status == PaymentStatus.RequiresManualReview && p.GatewayTransactionId == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.GatewayTransactionId, transactionId)
                    .SetProperty(p => p.UpdatedAt, now), ct);
        }
        catch (Npgsql.PostgresException ex) when (ex.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation)
        {
            return Results.Conflict(ErrorResponse.Conflict("This gateway transaction id is already recorded on another payment.", code: "DUPLICATE_RESOURCE", traceId: traceId));
        }

        if (updated == 0)
            return Results.Conflict(ErrorResponse.Conflict("The payment changed while recording the transaction id. Reload and try again.", code: "INVALID_PAYMENT_STATE", traceId: traceId));

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId.Value,
            payment.TenantId,
            ModuleNames.Core,
            "Payment",
            payment.Id.ToString(),
            AuditActionType.PaymentTransactionReconciled,
            JsonSerializer.Serialize(new { GatewayTransactionId = (string?)null }),
            JsonSerializer.Serialize(new { GatewayTransactionId = transactionId, RecordedByRole = currentUser.Role }),
            request.Reason.Trim()));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Results.Ok(await AdminPaymentEndpoints.ProjectAndEnrichSinglePaymentAsync(paymentId, db, ct));
    }
}
