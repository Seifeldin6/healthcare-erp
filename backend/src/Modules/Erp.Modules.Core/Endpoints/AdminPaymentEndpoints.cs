using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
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
            .RequireAuthorization(Policies.SuperAdmin);

        group.MapGet("/", GetPaymentsForAdmin)
            .WithName("AdminGetPayments")
            .Produces<PagedResult<AdminPaymentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<IResult> GetPaymentsForAdmin(
        [AsParameters] PagedRequest pagedRequest,
        string? status,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (targetStatuses, parseError) = ParseStatusFilter(status, httpContext.TraceIdentifier);
        if (parseError is not null)
            return parseError;

        var query = db.Payments
            .AsNoTracking()
            .Where(p => !p.IsDeleted && targetStatuses!.Contains(p.Status))
            .OrderByDescending(p => p.CreatedAtUtc);

        return Results.Ok(await ProjectAndEnrichPaymentsAsync(query, pagedRequest, db, ct, forPlatformOwner: true));
    }

    internal static (List<PaymentStatus>? Statuses, IResult? Error) ParseStatusFilter(string? status, string traceId)
    {
        if (string.IsNullOrWhiteSpace(status))
            return ([PaymentStatus.RefundPending, PaymentStatus.RequiresManualReview], null);

        var targetStatuses = new List<PaymentStatus>();
        var parts = status.Split([',', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            if (!Enum.TryParse<PaymentStatus>(part, true, out var parsed))
            {
                return (null, Results.BadRequest(ErrorResponse.BadRequest(
                    $"Invalid payment status filter '{part}'.",
                    code: "VALIDATION_ERROR",
                    traceId: traceId)));
            }
            targetStatuses.Add(parsed);
        }

        return (targetStatuses, null);
    }

    internal static async Task<PagedResult<AdminPaymentResponse>> ProjectAndEnrichPaymentsAsync(
        IQueryable<Payment> query,
        PagedRequest pagedRequest,
        CoreDbContext db,
        CancellationToken ct,
        bool forPlatformOwner = false)
    {
        var paged = await query
            .Select(p => new AdminPaymentResponse(
                p.Id,
                p.PatientId,
                null,
                p.TenantId,
                p.ProviderUserId,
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
            return paged;

        // The platform owner sees no patient personal data: no names, and no free-text refund reasons (they can carry the
        // patient's own cancellation text).
        if (forPlatformOwner)
        {
            return PagedResult<AdminPaymentResponse>.Create(
                paged.Items.Select(i => i with { RefundReason = null }).ToList(),
                paged.TotalCount,
                paged.PageNumber,
                paged.PageSize);
        }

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

        return PagedResult<AdminPaymentResponse>.Create(
            enriched,
            paged.TotalCount,
            paged.PageNumber,
            paged.PageSize);
    }

    internal static async Task<AdminPaymentResponse> ProjectAndEnrichSinglePaymentAsync(
        Guid paymentId,
        CoreDbContext db,
        CancellationToken ct)
    {
        var item = await db.Payments
            .AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => new AdminPaymentResponse(
                p.Id,
                p.PatientId,
                null,
                p.TenantId,
                p.ProviderUserId,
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

        var patientName = await (
            from p in db.Patients.AsNoTracking()
            join u in db.Users.AsNoTracking() on p.UserId equals u.Id
            where p.Id == item.PatientId
            select u.FullName
        ).FirstOrDefaultAsync(ct);

        return item with { PatientName = patientName };
    }

    public sealed record AdminPaymentResponse(
        Guid Id,
        Guid PatientId,
        string? PatientName,
        Guid? TenantId,
        Guid? ProviderUserId,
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
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset? PaidAtUtc);
}
