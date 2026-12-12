using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Payouts;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Erp.Modules.Core.Endpoints;

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/core/payments");

        group.MapPost("/checkout", Checkout)
            .RequireAuthorization(Policies.PatientOnly)
            .RequireLegalAcceptance()
            .RequirePaymentGateway()
            .WithName("Checkout")
            .WithErrorCodes("CONSULTATION_NOT_FOUND", "PAYMENT_ALREADY_EXISTS", "FEE_APPROVAL_REQUIRED", "INVALID_STATUS_TRANSITION", "CONSULTATION_EXPIRED", "SLOT_UNAVAILABLE", "AMOUNT_MISMATCH", "CURRENCY_MISMATCH", "INVALID_AMOUNT", "COMMISSION_RATE_NOT_SET", "PAYMENT_GATEWAY_FAILED", "PAYMENT_REQUIRES_MANUAL_REVIEW")
            .Produces<PaymentCheckoutResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        if (app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            group.MapPost("/mock-pay", Checkout)
                .RequireAuthorization(Policies.PatientOnly)
                .RequireLegalAcceptance()
                .RequirePaymentGateway()
                .WithName("MockPay")
                .WithErrorCodes("CONSULTATION_NOT_FOUND", "PAYMENT_ALREADY_EXISTS", "FEE_APPROVAL_REQUIRED", "INVALID_STATUS_TRANSITION", "CONSULTATION_EXPIRED", "SLOT_UNAVAILABLE", "AMOUNT_MISMATCH", "CURRENCY_MISMATCH", "INVALID_AMOUNT", "COMMISSION_RATE_NOT_SET", "PAYMENT_GATEWAY_FAILED", "PAYMENT_REQUIRES_MANUAL_REVIEW")
                .Produces<PaymentCheckoutResponse>(StatusCodes.Status200OK)
                .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
                .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
                .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
                .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
                .Produces<ErrorResponse>(StatusCodes.Status409Conflict);
        }

        return app;
    }

    private static async Task<IResult> Checkout(
        PaymentCheckoutRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IConsultantMetricsReader consultantLookup,
        PaymentOptions paymentOptions,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        // Resolved here, after RequirePaymentGateway answered 503 when no gateway is registered.
        var paymentGateway = httpContext.RequestServices.GetRequiredService<IPaymentGateway>();
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: traceId), statusCode: StatusCodes.Status401Unauthorized);

        var patient = await db.Patients.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == currentUser.UserId.Value, ct);
        if (patient is null)
            return Results.NotFound(ErrorResponse.NotFound("Patient profile could not be found.", code: "PATIENT_NOT_FOUND", traceId: traceId));

        // Every check below runs before the gateway is called: a rejected checkout never charges the patient.
        var target = await consultantLookup.GetConsultationPaymentTargetAsync(request.ConsultationId, ct);
        if (target is null)
            return Results.NotFound(ErrorResponse.NotFound("The requested consultation could not be found.", code: "CONSULTATION_NOT_FOUND", traceId: traceId));

        // A dependent's consultation is paid by the acting guardian while the family link stays open; nobody else pays it.
        var isPayer = target.ActingGuardianPatientId is { } guardianPatientId
            ? guardianPatientId == patient.Id &&
              await httpContext.RequestServices.GetRequiredService<IPatientGuardianshipReader>().IsGuardianOfAsync(patient.Id, target.PatientId, ct)
            : target.PatientId == patient.Id;
        if (!isPayer)
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: traceId), statusCode: StatusCodes.Status403Forbidden);

        var hasActivePayment = await db.Payments.AsNoTracking().AnyAsync(p =>
            p.ReferenceModule == ModuleNames.Consultations &&
            p.ReferenceEntityId == request.ConsultationId &&
            p.Status != PaymentStatus.Failed &&
            !p.IsDeleted, ct);
        if (hasActivePayment)
            return Results.Conflict(ErrorResponse.Conflict("A payment for this consultation already exists.", code: "PAYMENT_ALREADY_EXISTS", traceId: traceId));

        if (target.IsAwaitingFeeApproval)
            return Results.Conflict(ErrorResponse.Conflict("The consultant changed the fee. Approve the new fee before paying.", code: "FEE_APPROVAL_REQUIRED", traceId: traceId));

        if (!target.IsAwaitingPayment)
            return Results.Conflict(ErrorResponse.Conflict($"Consultation must be in AcceptedAwaitingPayment status to be paid (current: {target.Status}).", code: "INVALID_STATUS_TRANSITION", traceId: traceId));

        if (target.IsRequestExpired)
            return Results.Conflict(ErrorResponse.Conflict("This consultation request has expired.", code: "CONSULTATION_EXPIRED", traceId: traceId));

        if (!target.HasValidSlotHold)
            return Results.Conflict(ErrorResponse.Conflict("The consultation's calendar slot is no longer held.", code: "SLOT_UNAVAILABLE", traceId: traceId));

        if (request.Amount != target.AgreedFeeAmount)
            return Results.BadRequest(ErrorResponse.BadRequest("The payment amount does not match the agreed consultation fee.", code: "AMOUNT_MISMATCH", traceId: traceId));

        var currency = paymentOptions.Currency;
        if (!string.IsNullOrWhiteSpace(request.Currency) && !string.Equals(request.Currency.Trim(), currency, StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest(ErrorResponse.BadRequest($"Payments are accepted in {currency} only.", code: "CURRENCY_MISMATCH", traceId: traceId));

        // No default commission: a consultant without a rate cannot be paid through the app. The rate read here is the
        // one in effect at payment time and is frozen on the payment's ledger entries.
        var commissionPercent = await ConsultantLedger.CurrentCommissionPercentAsync(db, target.ConsultantUserId, DateTimeOffset.UtcNow, ct);
        if (commissionPercent is null)
            return Results.Conflict(ErrorResponse.Conflict("This consultant cannot be paid through the app yet. Please try again later.", code: "COMMISSION_RATE_NOT_SET", traceId: traceId));

        var payment = Payment.Create(
            patient.Id,
            target.TenantId,
            request.ConsultationId,
            referenceModule: ModuleNames.Consultations,
            target.AgreedFeeAmount,
            currency,
            gatewayProvider: paymentGateway.ProviderName,
            gatewayTransactionId: null,
            providerUserId: target.ConsultantUserId);

        // The pending row claims the consultation: the partial unique index on (ReferenceModule, ReferenceEntityId)
        // rejects a concurrent second checkout before it can reach the gateway.
        db.Payments.Add(payment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict(ErrorResponse.Conflict("A payment for this consultation already exists.", code: "PAYMENT_ALREADY_EXISTS", traceId: traceId));
        }

        // From here on a client disconnect must not interrupt the charge or its bookkeeping: every gateway call and write
        // uses CancellationToken.None, so the payment never stays Pending because the request was aborted.
        // The payment row id is the idempotency key: a retry after a decline is a new attempt with a new key, while the
        // partial unique index still allows only one live charge per consultation.
        var gatewayOutcome = await paymentGateway.ChargeAsync(
            target.AgreedFeeAmount, currency, $"Consultation {request.ConsultationId}", GatewayIdempotencyKey(payment.Id));

        if (gatewayOutcome.Result == ChargeResult.NotCharged)
        {
            payment.MarkAsFailed();
            await db.SaveChangesAsync(CancellationToken.None);
            return Results.Conflict(ErrorResponse.Conflict("The payment could not be completed. No charge was recorded.", code: "PAYMENT_GATEWAY_FAILED", traceId: traceId));
        }

        var transactionId = gatewayOutcome.TransactionId!;
        if (gatewayOutcome.Result == ChargeResult.Unknown)
        {
            await FlagForManualReviewAsync(db, payment.Id, transactionId, "The gateway did not confirm the charge outcome; reconcile it with the gateway before refunding or retrying.", CancellationToken.None);
            return ManualReviewResult(traceId);
        }

        // The paid status, the consultant's pending earning and commission entries, and the event that confirms the
        // consultation commit together; confirmation is delivered right after commit and retried from the outbox if it fails.
        try
        {
            payment.MarkAsPaid(transactionId);
            ConsultantLedger.RecordEarning(db, payment, target.ConsultantUserId, commissionPercent.Value, DateTimeOffset.UtcNow);
            db.AddIntegrationEvent(new ConsultationPaidIntegrationEvent(
                request.ConsultationId,
                patient.Id,
                payment.Id,
                payment.Amount,
                DateTimeOffset.UtcNow,
                target.ConsultantUserId,
                target.TenantId));
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            await FlagForManualReviewAsync(db, payment.Id, transactionId, "Charge captured but the payment record could not be updated.", CancellationToken.None);
            return ManualReviewResult(traceId);
        }

        db.Entry(payment).State = EntityState.Detached;
        await events.FlushPendingAsync(CancellationToken.None);

        // The consultation side reports a slot or status race by moving the payment to manual review.
        var status = await db.Payments.AsNoTracking().Where(p => p.Id == payment.Id).Select(p => p.Status).FirstAsync(CancellationToken.None);
        if (status == PaymentStatus.RequiresManualReview)
            return ManualReviewResult(traceId);

        return Results.Ok(new PaymentCheckoutResponse(payment.Id, PaymentStatus.Paid.ToString(), transactionId));
    }

    private static async Task FlagForManualReviewAsync(CoreDbContext db, Guid paymentId, string transactionId, string reason, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var flagged = await db.Payments
            .Where(p => p.Id == paymentId && (p.Status == PaymentStatus.Pending || p.Status == PaymentStatus.Paid))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, PaymentStatus.RequiresManualReview)
                .SetProperty(p => p.GatewayTransactionId, transactionId)
                .SetProperty(p => p.ManualReviewReason, reason)
                .SetProperty(p => p.UpdatedAt, now), ct);

        if (flagged == 0)
        {
            // The stuck-charge sweeper may have moved the row to review first; the captured transaction id is still kept,
            // because a refund needs it.
            flagged = await db.Payments
                .Where(p => p.Id == paymentId && p.Status == PaymentStatus.RequiresManualReview && p.GatewayTransactionId == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.GatewayTransactionId, transactionId)
                    .SetProperty(p => p.UpdatedAt, now), ct);
            if (flagged == 0)
                return;
        }

        var tenantId = await db.Payments.AsNoTracking().Where(p => p.Id == paymentId).Select(p => p.TenantId).FirstOrDefaultAsync(ct);
        db.ChangeTracker.Clear();
        db.AuditLogs.Add(AuditLog.Create(
            null,
            tenantId,
            ModuleNames.Core,
            "Payment",
            paymentId.ToString(),
            AuditActionType.PaymentRequiresManualReview,
            null,
            JsonSerializer.Serialize(new { Status = PaymentStatus.RequiresManualReview.ToString(), GatewayTransactionId = transactionId }),
            reason));
        await db.SaveChangesAsync(ct);
    }

    internal static string GatewayIdempotencyKey(Guid paymentId) => $"consultation-payment-{paymentId}";

    private static IResult ManualReviewResult(string traceId)
        => Results.Conflict(ErrorResponse.Conflict(
            "The payment was captured but the consultation could not be confirmed. It has been flagged for refund review.",
            code: "PAYMENT_REQUIRES_MANUAL_REVIEW",
            traceId: traceId));

    public sealed record PaymentCheckoutRequest(
        Guid ConsultationId,
        decimal Amount,
        string? Currency = null);

    public sealed record PaymentCheckoutResponse(
        Guid PaymentId,
        string Status,
        string? GatewayTransactionId);
}
