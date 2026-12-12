using System.Security.Cryptography;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Payouts;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Printing;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Endpoints;

// Consultant commission, ledger and payouts. SuperAdmin routes identify a consultant by the consultant profile id (as
// the other /api/admin/consultants routes do) and never return patient data or consultation contents; consultant routes
// read only the caller's own ledger, statements and payout account.
public static class ConsultantPayoutEndpoints
{
    public const int MaxReportDays = 366;

    public static IEndpointRouteBuilder MapConsultantPayoutEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization(Policies.SuperAdmin);

        admin.MapPut("/consultants/{consultantId:guid}/commission", SetCommissionRate)
            .WithName("SetConsultantCommissionRate")
            .WithSummary("Sets the consultant's commission percent from now or a future moment (never retroactive); audited.")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "DUPLICATE_RESOURCE")
            .Produces<CommissionRateHistoryResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapGet("/consultants/{consultantId:guid}/commission", GetCommissionHistory)
            .WithName("GetConsultantCommissionRates")
            .WithSummary("The consultant's current commission percent and its history, newest first.")
            .WithErrorCodes("CONSULTANT_NOT_FOUND")
            .Produces<CommissionRateHistoryResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        admin.MapPost("/consultants/{consultantId:guid}/payout-hold", PlacePayoutHold)
            .WithName("PlaceConsultantPayoutHold")
            .WithSummary("Stops payouts to the consultant until the hold is released; audited. Placing it again changes nothing.")
            .WithErrorCodes("CONSULTANT_NOT_FOUND")
            .Produces<PayoutHoldResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        admin.MapDelete("/consultants/{consultantId:guid}/payout-hold", ReleasePayoutHold)
            .WithName("ReleaseConsultantPayoutHold")
            .WithSummary("Releases the consultant's payout hold (reason query parameter is required); audited.")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "VALIDATION_ERROR")
            .Produces<PayoutHoldResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        admin.MapPost("/consultants/{consultantId:guid}/ledger-adjustments", AddLedgerAdjustment)
            .WithName("AddConsultantLedgerAdjustment")
            .WithSummary("Adds a signed adjustment to the consultant's available balance, with a reason; audited.")
            .WithErrorCodes("CONSULTANT_NOT_FOUND", "INVALID_AMOUNT")
            .Produces<LedgerEntryResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        admin.MapGet("/payouts", ListPayouts)
            .WithName("AdminListConsultantPayouts")
            .WithSummary("Consultant payouts, newest first; filter by status (Failed and RequiresManualReview need attention), consultantUserId and creation range.")
            .WithErrorCodes("VALIDATION_ERROR")
            .Produces<PagedResult<PayoutResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        admin.MapPost("/payouts/{payoutId:guid}/resolve", ResolvePayout)
            .WithName("ResolveConsultantPayout")
            .WithSummary("Resolves a payout in RequiresManualReview after checking the gateway: Paid keeps the balance claimed, Failed returns it; audited.")
            .WithErrorCodes("PAYOUT_NOT_FOUND", "PAYOUT_NOT_RESOLVABLE")
            .Produces<PayoutResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapGet("/reports/commission", GetCommissionReport)
            .WithName("GetCommissionRevenueReport")
            .WithSummary("Platform commission (net of refunds) by UTC month or by consultant, from ledger entries created in the range.")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<CommissionReportResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        admin.MapGet("/reports/payouts", GetPayoutsReport)
            .WithName("GetConsultantPayoutsReport")
            .WithSummary("Consultant payouts by status (count and amount) for payouts created in the range.")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<PayoutsReportResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        admin.MapGet("/reports/consultant-balances", GetBalancesReport)
            .WithName("GetConsultantBalancesReport")
            .WithSummary("Outstanding consultant balances (pending and available), with payout hold, payout account and commission state.")
            .Produces<PagedResult<ConsultantBalanceRow>>(StatusCodes.Status200OK);

        // Money already earned stays readable (and the payout account settable) while a tenant's Consultations module is
        // read-only; independent consultants have no tenant to gate.
        var me = app.MapGroup("/api/consultants/me")
            .RequireAuthorization(Policies.ClinicalStaff)
            .RequireModule(ModuleNames.Consultations);

        me.MapGet("/earnings", GetMyEarnings)
            .WithName("GetMyConsultantEarnings")
            .WithSummary("The caller's pending and available balance, current commission percent and ledger entries (newest first).")
            .Produces<EarningsResponse>(StatusCodes.Status200OK);

        me.MapGet("/statements", GetMyStatements)
            .WithName("GetMyConsultantStatements")
            .WithSummary("The caller's weekly statements, newest first.")
            .Produces<PagedResult<StatementResponse>>(StatusCodes.Status200OK);

        me.MapGet("/statements/{statementId:guid}/print", GetMyStatementDocument)
            .WithName("GetMyConsultantStatementDocument")
            .WithSummary("A weekly statement as structured JSON with a thermal layout (columns query, 24 to 64); consultation ids and amounts only.")
            .WithErrorCodes("STATEMENT_NOT_FOUND")
            .Produces<PrintableDocument>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        me.MapGet("/statements/{statementId:guid}/print.pdf", GetMyStatementPdf)
            .WithName("GetMyConsultantStatementPdf")
            .WithSummary("A weekly statement as a server-rendered PDF.")
            .WithErrorCodes("STATEMENT_NOT_FOUND")
            .Produces<byte[]>(StatusCodes.Status200OK, SimplePdfWriter.ContentType)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        me.MapGet("/payout-account", GetMyPayoutAccount)
            .WithName("GetMyPayoutAccount")
            .WithSummary("The caller's payout account with masked details (last 4 characters only).")
            .WithErrorCodes("PAYOUT_ACCOUNT_NOT_FOUND")
            .Produces<PayoutAccountResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        me.MapPut("/payout-account", SetMyPayoutAccount)
            .AllowWhenModuleReadOnly()
            .WithName("SetMyPayoutAccount")
            .WithSummary("Sets the caller's payout account (stored encrypted). A change is audited, notified, and waits Payouts:AccountChangeHoldHours before payouts use it.")
            .Produces<PayoutAccountResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<IResult> SetCommissionRate(
        Guid consultantId,
        SetCommissionRateRequest request,
        ICurrentUserService currentUser,
        IConsultantMetricsReader consultants,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var consultant = await consultants.GetConsultantAccountAsync(consultantId, ct);
        if (consultant is null)
            return ConsultantNotFound(httpContext);

        var now = DateTimeOffset.UtcNow;
        var effectiveFrom = request.EffectiveFromUtc?.ToUniversalTime() ?? now;
        if (effectiveFrom < now)
            return Results.BadRequest(ErrorResponse.BadRequest("A commission rate cannot take effect in the past.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var previous = await ConsultantLedger.CurrentCommissionPercentAsync(db, consultant.UserId, effectiveFrom, ct);
        var rate = ConsultantCommissionRate.Create(consultant.UserId, request.Percent, effectiveFrom, currentUser.UserId, request.Reason, now);
        db.ConsultantCommissionRates.Add(rate);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            consultant.TenantId,
            ModuleNames.Core,
            nameof(ConsultantCommissionRate),
            rate.Id.ToString(),
            AuditActionType.ChangeCommissionRate,
            previous is null ? null : JsonSerializer.Serialize(new { ConsultantProfileId = consultantId, Percent = previous }),
            JsonSerializer.Serialize(new { ConsultantProfileId = consultantId, rate.Percent, rate.EffectiveFromUtc }),
            request.Reason.Trim()));
        await db.SaveChangesAsync(ct);

        return Results.Ok(await BuildCommissionHistoryAsync(db, consultant, ct));
    }

    private static async Task<IResult> GetCommissionHistory(
        Guid consultantId,
        IConsultantMetricsReader consultants,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var consultant = await consultants.GetConsultantAccountAsync(consultantId, ct);
        return consultant is null ? ConsultantNotFound(httpContext) : Results.Ok(await BuildCommissionHistoryAsync(db, consultant, ct));
    }

    private static async Task<CommissionRateHistoryResponse> BuildCommissionHistoryAsync(CoreDbContext db, ConsultantAccountInfo consultant, CancellationToken ct)
    {
        var rates = await db.ConsultantCommissionRates.AsNoTracking()
            .Where(r => r.ConsultantUserId == consultant.UserId)
            .OrderByDescending(r => r.EffectiveFromUtc)
            .Select(r => new CommissionRateResponse(r.Id, r.Percent, r.EffectiveFromUtc, r.SetByUserId, r.Reason, r.CreatedAt))
            .ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var current = rates.FirstOrDefault(r => r.EffectiveFromUtc <= now)?.Percent;
        return new CommissionRateHistoryResponse(consultant.ProfileId, consultant.UserId, current, rates);
    }

    private static async Task<IResult> PlacePayoutHold(
        Guid consultantId,
        PayoutHoldRequest request,
        ICurrentUserService currentUser,
        IConsultantMetricsReader consultants,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var consultant = await consultants.GetConsultantAccountAsync(consultantId, ct);
        if (consultant is null)
            return ConsultantNotFound(httpContext);

        var open = await db.ConsultantPayoutHolds.AsNoTracking()
            .FirstOrDefaultAsync(h => h.ConsultantUserId == consultant.UserId && h.ReleasedAtUtc == null, ct);
        if (open is not null)
            return Results.Ok(MapHold(consultant, open));

        var now = DateTimeOffset.UtcNow;
        var hold = ConsultantPayoutHold.Place(consultant.UserId, currentUser.UserId!.Value, request.Reason, now);
        db.ConsultantPayoutHolds.Add(hold);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            consultant.TenantId,
            ModuleNames.Core,
            nameof(ConsultantPayoutHold),
            hold.Id.ToString(),
            AuditActionType.PlacePayoutHold,
            null,
            JsonSerializer.Serialize(new { ConsultantProfileId = consultantId, OnHold = true }),
            hold.Reason));
        await db.SaveChangesAsync(ct);

        return Results.Ok(MapHold(consultant, hold));
    }

    private static async Task<IResult> ReleasePayoutHold(
        Guid consultantId,
        string? reason,
        ICurrentUserService currentUser,
        IConsultantMetricsReader consultants,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            return Results.BadRequest(ErrorResponse.BadRequest("A reason (at most 1000 characters) is required to release a payout hold.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var consultant = await consultants.GetConsultantAccountAsync(consultantId, ct);
        if (consultant is null)
            return ConsultantNotFound(httpContext);

        var open = await db.ConsultantPayoutHolds
            .FirstOrDefaultAsync(h => h.ConsultantUserId == consultant.UserId && h.ReleasedAtUtc == null, ct);
        if (open is null)
            return Results.Ok(MapHold(consultant, null));

        open.Release(currentUser.UserId!.Value, reason, DateTimeOffset.UtcNow);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            consultant.TenantId,
            ModuleNames.Core,
            nameof(ConsultantPayoutHold),
            open.Id.ToString(),
            AuditActionType.ReleasePayoutHold,
            JsonSerializer.Serialize(new { ConsultantProfileId = consultantId, OnHold = true }),
            JsonSerializer.Serialize(new { ConsultantProfileId = consultantId, OnHold = false }),
            reason.Trim()));
        await db.SaveChangesAsync(ct);

        return Results.Ok(MapHold(consultant, null));
    }

    private static async Task<IResult> AddLedgerAdjustment(
        Guid consultantId,
        LedgerAdjustmentRequest request,
        ICurrentUserService currentUser,
        IConsultantMetricsReader consultants,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var consultant = await consultants.GetConsultantAccountAsync(consultantId, ct);
        if (consultant is null)
            return ConsultantNotFound(httpContext);

        var entry = ConsultantLedgerEntry.Adjustment(consultant.UserId, request.Amount, currentUser.UserId!.Value, request.Reason, DateTimeOffset.UtcNow);
        db.ConsultantLedgerEntries.Add(entry);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            consultant.TenantId,
            ModuleNames.Core,
            nameof(ConsultantLedgerEntry),
            entry.Id.ToString(),
            AuditActionType.AddLedgerAdjustment,
            null,
            JsonSerializer.Serialize(new { ConsultantProfileId = consultantId, entry.Amount }),
            entry.Reason));
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/v1/admin/reports/consultant-balances", MapEntry(entry));
    }

    private static async Task<IResult> ListPayouts(
        [AsParameters] PayoutListQuery query,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var payouts = db.ConsultantPayouts.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!Enum.TryParse<PayoutStatus>(query.Status, ignoreCase: true, out var status) || !Enum.IsDefined(status))
                return Results.BadRequest(ErrorResponse.BadRequest("status must be Pending, Processing, Paid, Failed or RequiresManualReview.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));
            payouts = payouts.Where(p => p.Status == status);
        }

        if (query.ConsultantUserId is { } consultantUserId)
            payouts = payouts.Where(p => p.ConsultantUserId == consultantUserId);
        if (query.From is { } from)
            payouts = payouts.Where(p => p.CreatedAt >= from.ToUniversalTime());
        if (query.To is { } to)
            payouts = payouts.Where(p => p.CreatedAt < to.ToUniversalTime());

        var page = await (
                from p in payouts
                join u in db.Users.AsNoTracking() on p.ConsultantUserId equals u.Id
                orderby p.CreatedAt descending, p.Id
                select new PayoutResponse(
                    p.Id, p.ConsultantUserId, u.FullName, p.PeriodStartUtc, p.PeriodEndUtc, p.Amount, p.Currency, p.Status.ToString(),
                    p.Method.ToString(), p.AccountMaskedSuffix, p.GatewayProvider, p.GatewayPayoutId, p.FailureCode, p.CreatedAt,
                    p.PaidAtUtc, p.FailedAtUtc, p.ResolvedByUserId, p.ResolutionReason))
            .ToPagedResultAsync(new PagedRequest { PageNumber = query.PageNumber ?? 1, PageSize = query.PageSize ?? OptionalPaging.DefaultPageSize }, ct);
        return Results.Ok(page);
    }

    private static async Task<IResult> ResolvePayout(
        Guid payoutId,
        ResolvePayoutRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var payout = await db.ConsultantPayouts.FirstOrDefaultAsync(p => p.Id == payoutId, ct);
        if (payout is null)
            return Results.NotFound(ErrorResponse.NotFound("The payout could not be found.", code: "PAYOUT_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        if (payout.Status != PayoutStatus.RequiresManualReview)
            return Results.Conflict(ErrorResponse.Conflict($"Only a payout in RequiresManualReview can be resolved (current: {payout.Status}).", code: "PAYOUT_NOT_RESOLVABLE", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var resolverId = currentUser.UserId!.Value;
        var reason = request.Reason.Trim();
        var audit = AuditLog.Create(
            resolverId,
            null,
            ModuleNames.Core,
            nameof(ConsultantPayout),
            payout.Id.ToString(),
            AuditActionType.ResolvePayout,
            JsonSerializer.Serialize(new { Status = payout.Status.ToString(), payout.FailureCode }),
            JsonSerializer.Serialize(new { Status = request.Outcome.ToString(), GatewayReference = request.GatewayReference }),
            reason);

        try
        {
            if (request.Outcome == PayoutResolution.Paid)
            {
                payout.ResolvePaid(request.GatewayReference, resolverId, reason, now);
                db.AuditLogs.Add(audit);
                await db.SaveChangesAsync(ct);
            }
            else
            {
                db.AuditLogs.Add(audit);
                await ConsultantPayoutRunner.ReturnFailedPayoutAsync(db, payout, null, now, ct, resolverId, reason);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(ErrorResponse.Conflict("The payout was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));
        }

        var name = await db.Users.AsNoTracking().Where(u => u.Id == payout.ConsultantUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return Results.Ok(new PayoutResponse(
            payout.Id, payout.ConsultantUserId, name ?? string.Empty, payout.PeriodStartUtc, payout.PeriodEndUtc, payout.Amount, payout.Currency,
            payout.Status.ToString(), payout.Method.ToString(), payout.AccountMaskedSuffix, payout.GatewayProvider, payout.GatewayPayoutId,
            payout.FailureCode, payout.CreatedAt, payout.PaidAtUtc, payout.FailedAtUtc, payout.ResolvedByUserId, payout.ResolutionReason));
    }

    private static async Task<IResult> GetCommissionReport(
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? groupBy,
        [AsParameters] OptionalPaging paging,
        CoreDbContext db,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var grouping = (groupBy ?? "month").Trim().ToLowerInvariant();
        if (InvalidRange(from, to) || grouping is not ("month" or "consultant"))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                $"from and to are required, to must be after from, the range is at most {MaxReportDays} days, and groupBy is month or consultant.",
                code: "INVALID_DATE_RANGE",
                traceId: httpContext.TraceIdentifier));
        }

        var start = from!.Value.ToUniversalTime();
        var end = to!.Value.ToUniversalTime();
        var entries = db.ConsultantLedgerEntries.AsNoTracking()
            .Where(e => e.CreatedAt >= start && e.CreatedAt < end &&
                        (e.EntryType == LedgerEntryType.Earning || e.EntryType == LedgerEntryType.Commission ||
                         e.EntryType == LedgerEntryType.CommissionReversal || e.EntryType == LedgerEntryType.RefundReversal));

        var totalCommission = -(await entries
            .Where(e => e.EntryType == LedgerEntryType.Commission || e.EntryType == LedgerEntryType.CommissionReversal)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m);

        IQueryable<CommissionRow> rows = grouping == "consultant"
            ? from e in entries
              join u in db.Users.AsNoTracking() on e.ConsultantUserId equals u.Id
              group e by new { e.ConsultantUserId, u.FullName } into g
              orderby g.Sum(x => x.EntryType == LedgerEntryType.Commission || x.EntryType == LedgerEntryType.CommissionReversal ? x.Amount : 0m), g.Key.FullName
              select new CommissionRow(
                  g.Key.ConsultantUserId.ToString(),
                  g.Key.FullName,
                  g.Sum(x => x.EntryType == LedgerEntryType.Earning ? 1 : 0),
                  g.Sum(x => x.EntryType == LedgerEntryType.Earning ? x.Amount : 0m),
                  -g.Sum(x => x.EntryType == LedgerEntryType.RefundReversal ? x.Amount : 0m),
                  -g.Sum(x => x.EntryType == LedgerEntryType.Commission || x.EntryType == LedgerEntryType.CommissionReversal ? x.Amount : 0m))
            : from e in entries
              group e by new { e.CreatedAt.Year, e.CreatedAt.Month } into g
              orderby g.Key.Year, g.Key.Month
              select new CommissionRow(
                  g.Key.Year.ToString() + "-" + (g.Key.Month < 10 ? "0" : "") + g.Key.Month.ToString(),
                  g.Key.Year.ToString() + "-" + (g.Key.Month < 10 ? "0" : "") + g.Key.Month.ToString(),
                  g.Sum(x => x.EntryType == LedgerEntryType.Earning ? 1 : 0),
                  g.Sum(x => x.EntryType == LedgerEntryType.Earning ? x.Amount : 0m),
                  -g.Sum(x => x.EntryType == LedgerEntryType.RefundReversal ? x.Amount : 0m),
                  -g.Sum(x => x.EntryType == LedgerEntryType.Commission || x.EntryType == LedgerEntryType.CommissionReversal ? x.Amount : 0m));

        var page = await rows.ToPagedResultAsync(paging, ct);
        return Results.Ok(new CommissionReportResponse(start, end, grouping, payments.Currency, totalCommission, page));
    }

    private static async Task<IResult> GetPayoutsReport(
        DateTimeOffset? from,
        DateTimeOffset? to,
        CoreDbContext db,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (InvalidRange(from, to))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                $"from and to are required, to must be after from, and the range is at most {MaxReportDays} days.",
                code: "INVALID_DATE_RANGE",
                traceId: httpContext.TraceIdentifier));
        }

        var start = from!.Value.ToUniversalTime();
        var end = to!.Value.ToUniversalTime();
        var byStatus = await db.ConsultantPayouts.AsNoTracking()
            .Where(p => p.CreatedAt >= start && p.CreatedAt < end)
            .GroupBy(p => p.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Amount = g.Sum(p => p.Amount) })
            .ToListAsync(ct);

        var rows = Enum.GetValues<PayoutStatus>()
            .Select(s => byStatus.FirstOrDefault(x => x.Status == s) is { } x
                ? new PayoutStatusRow(s.ToString(), x.Count, x.Amount)
                : new PayoutStatusRow(s.ToString(), 0, 0m))
            .ToList();
        return Results.Ok(new PayoutsReportResponse(start, end, payments.Currency, rows));
    }

    private static async Task<IResult> GetBalancesReport(
        [AsParameters] OptionalPaging paging,
        CoreDbContext db,
        IOptions<PayoutOptions> options,
        PaymentOptions payments,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var holdHours = options.Value.AccountChangeHoldHours;
        var page = await (
                from b in ConsultantLedger.Balances(db)
                join u in db.Users.AsNoTracking() on b.ConsultantUserId equals u.Id
                where b.PendingAmount != 0m || b.AvailableAmount != 0m
                orderby b.AvailableAmount descending, u.FullName
                select new ConsultantBalanceRow(
                    b.ConsultantUserId,
                    u.FullName,
                    payments.Currency,
                    b.PendingAmount,
                    b.AvailableAmount,
                    db.ConsultantPayoutHolds.Any(h => h.ConsultantUserId == b.ConsultantUserId && h.ReleasedAtUtc == null),
                    db.ConsultantPayoutAccounts.Any(a => a.ConsultantUserId == b.ConsultantUserId),
                    db.ConsultantPayoutAccounts.Where(a => a.ConsultantUserId == b.ConsultantUserId).Select(a => (DateTimeOffset?)a.ChangedAtUtc.AddHours(holdHours)).FirstOrDefault(),
                    db.ConsultantCommissionRates
                        .Where(r => r.ConsultantUserId == b.ConsultantUserId && r.EffectiveFromUtc <= now)
                        .OrderByDescending(r => r.EffectiveFromUtc)
                        .Select(r => (decimal?)r.Percent)
                        .FirstOrDefault()))
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(page);
    }

    private static async Task<IResult> GetMyEarnings(
        [AsParameters] OptionalPaging paging,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IOptions<PayoutOptions> options,
        PaymentOptions payments,
        CancellationToken ct)
    {
        var userId = currentUser.UserId!.Value;
        var now = DateTimeOffset.UtcNow;
        var balance = await ConsultantLedger.BalanceAsync(db, userId, ct);
        var onHold = await db.ConsultantPayoutHolds.AsNoTracking().AnyAsync(h => h.ConsultantUserId == userId && h.ReleasedAtUtc == null, ct);
        var percent = await ConsultantLedger.CurrentCommissionPercentAsync(db, userId, now, ct);
        var entries = await db.ConsultantLedgerEntries.AsNoTracking()
            .Where(e => e.ConsultantUserId == userId)
            .OrderByDescending(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Select(e => new LedgerEntryResponse(
                e.Id, e.EntryType.ToString(), e.Amount, e.CommissionPercent, e.ConsultationId, e.PaymentId, e.PayoutId,
                e.State.ToString(), e.AvailableAtUtc, e.CreatedAt, e.Reason))
            .ToPagedResultAsync(paging, ct);

        return Results.Ok(new EarningsResponse(
            payments.Currency,
            balance.PendingAmount,
            balance.AvailableAmount,
            onHold,
            percent,
            options.Value.MinimumAmount,
            PayoutSchedule.Next(now, options.Value).RunAtUtc,
            entries));
    }

    private static async Task<IResult> GetMyStatements(
        [AsParameters] OptionalPaging paging,
        ICurrentUserService currentUser,
        CoreDbContext db,
        CancellationToken ct)
    {
        var userId = currentUser.UserId!.Value;
        var page = await (
                from s in db.ConsultantStatements.AsNoTracking()
                where s.ConsultantUserId == userId
                join p in db.ConsultantPayouts.AsNoTracking() on s.PayoutId equals (Guid?)p.Id into payouts
                from p in payouts.DefaultIfEmpty()
                orderby s.WeekStartUtc descending
                select new StatementResponse(
                    s.Id, s.WeekStartUtc, s.WeekEndUtc, s.ConsultationsPaid, s.Gross, s.Commission, s.Refunds, s.Adjustments, s.Net,
                    s.Currency, s.PayoutId, p == null ? null : (decimal?)p.Amount, p == null ? null : p.Status.ToString()))
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(page);
    }

    private static async Task<IResult> GetMyStatementDocument(
        Guid statementId, int? columns, ICurrentUserService currentUser, CoreDbContext db, IOptions<PayoutOptions> options,
        HttpContext httpContext, CancellationToken ct)
    {
        var document = await BuildStatementDocumentAsync(statementId, columns, currentUser.UserId!.Value, db, options.Value, ct);
        return document is null ? StatementNotFound(httpContext) : Results.Ok(document);
    }

    private static async Task<IResult> GetMyStatementPdf(
        Guid statementId, ICurrentUserService currentUser, CoreDbContext db, IOptions<PayoutOptions> options,
        HttpContext httpContext, CancellationToken ct)
    {
        var document = await BuildStatementDocumentAsync(statementId, null, currentUser.UserId!.Value, db, options.Value, ct);
        return document is null
            ? StatementNotFound(httpContext)
            : Results.File(SimplePdfWriter.Render(document), SimplePdfWriter.ContentType, $"statement-{document.DocumentNumber}.pdf");
    }

    // Lines carry consultation ids and amounts only, never a patient's name or the consultation's content.
    private static async Task<PrintableDocument?> BuildStatementDocumentAsync(
        Guid statementId, int? columns, Guid userId, CoreDbContext db, PayoutOptions options, CancellationToken ct)
    {
        var statement = await db.ConsultantStatements.AsNoTracking().FirstOrDefaultAsync(s => s.Id == statementId && s.ConsultantUserId == userId, ct);
        if (statement is null)
            return null;

        var consultantName = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
        var payout = statement.PayoutId is { } payoutId
            ? await db.ConsultantPayouts.AsNoTracking().Where(p => p.Id == payoutId).Select(p => new { p.Amount, p.Status }).FirstOrDefaultAsync(ct)
            : null;
        var lines = await db.ConsultantLedgerEntries.AsNoTracking()
            .Where(e => e.ConsultantUserId == userId && e.ConsultationId != null &&
                        e.CreatedAt >= statement.WeekStartUtc && e.CreatedAt < statement.WeekEndUtc)
            .GroupBy(e => e.ConsultationId!.Value)
            .Select(g => new
            {
                ConsultationId = g.Key,
                Gross = g.Sum(e => e.EntryType == LedgerEntryType.Earning ? e.Amount : 0m),
                Commission = -g.Sum(e => e.EntryType == LedgerEntryType.Commission || e.EntryType == LedgerEntryType.CommissionReversal ? e.Amount : 0m),
                Refunded = -g.Sum(e => e.EntryType == LedgerEntryType.RefundReversal ? e.Amount : 0m)
            })
            .OrderBy(l => l.ConsultationId)
            .ToListAsync(ct);

        var currency = statement.Currency;
        string Money(decimal amount) => $"{amount:0.00} {currency}";
        var zone = options.Zone;
        var weekFrom = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(statement.WeekStartUtc, zone).DateTime);
        var weekTo = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(statement.WeekEndUtc, zone).DateTime).AddDays(-1);

        var sections = new List<PrintSection>
        {
            new("Consultant", [new PrintField("Name", consultantName), new PrintField("Week", $"{weekFrom:yyyy-MM-dd} to {weekTo:yyyy-MM-dd}")]),
            new("Summary",
            [
                new PrintField("Consultations paid", statement.ConsultationsPaid.ToString()),
                new PrintField("Gross", Money(statement.Gross)),
                new PrintField("Commission", Money(statement.Commission)),
                new PrintField("Refunds", Money(statement.Refunds)),
                new PrintField("Adjustments", Money(statement.Adjustments)),
                new PrintField("Net", Money(statement.Net)),
                new PrintField("Payout", payout is null ? "None this week" : $"{Money(payout.Amount)} ({payout.Status})")
            ])
        };
        if (lines.Count > 0)
        {
            sections.Add(new PrintSection("Consultations", lines
                .Select(l => new PrintField(
                    $"Consultation {l.ConsultationId:N}",
                    $"gross {Money(l.Gross)}, commission {Money(l.Commission)}, refunded {Money(l.Refunded)}"))
                .ToList()));
        }

        return PrintableDocumentBuilder.Create(
            "ConsultantStatement",
            $"ST-{weekFrom:yyyyMMdd}-{statement.Id.ToString("N")[..8].ToUpperInvariant()}",
            "Weekly earnings statement",
            statement.CreatedAt,
            options.StatementIssuerName,
            null,
            null,
            sections,
            "Amounts are net of the platform commission and refunds. Refunds after a payout appear in the week they happen.",
            PrintableDocumentBuilder.ClampColumns(columns));
    }

    private static async Task<IResult> GetMyPayoutAccount(
        ICurrentUserService currentUser,
        CoreDbContext db,
        IOptions<PayoutOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userId = currentUser.UserId!.Value;
        var account = await db.ConsultantPayoutAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.ConsultantUserId == userId, ct);
        return account is null
            ? Results.NotFound(ErrorResponse.NotFound("No payout account is set yet.", code: "PAYOUT_ACCOUNT_NOT_FOUND", traceId: httpContext.TraceIdentifier))
            : Results.Ok(MapAccount(account, options.Value.AccountChangeHoldHours));
    }

    private static async Task<IResult> SetMyPayoutAccount(
        SetPayoutAccountRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IFieldEncryptor encryptor,
        NotificationDispatcher notifications,
        IOptions<PayoutOptions> options,
        CancellationToken ct)
    {
        var userId = currentUser.UserId!.Value;
        var details = new string(request.AccountNumber.Where(c => !char.IsWhiteSpace(c)).ToArray());
        var now = DateTimeOffset.UtcNow;

        var account = await db.ConsultantPayoutAccounts.FirstOrDefaultAsync(a => a.ConsultantUserId == userId, ct);
        if (account is not null && account.Method == request.Method && account.HolderName == request.HolderName.Trim() &&
            account.BankName == (string.IsNullOrWhiteSpace(request.BankName) ? null : request.BankName.Trim()) &&
            SameDetails(encryptor, account, details))
        {
            // Saving the same account again is not a change: the payout hold is not restarted.
            return Results.Ok(MapAccount(account, options.Value.AccountChangeHoldHours));
        }

        var old = account is null ? null : new { Method = account.Method.ToString(), account.HolderName, account.BankName, account.MaskedSuffix };
        if (account is null)
        {
            account = ConsultantPayoutAccount.Create(userId, now);
            db.ConsultantPayoutAccounts.Add(account);
        }

        var encrypted = encryptor.Encrypt(details);
        account.Set(request.Method, request.HolderName, request.BankName, encrypted.Ciphertext, encrypted.KeyId, ConsultantPayoutAccount.Mask(details), now);
        db.AuditLogs.Add(AuditLog.Create(
            userId,
            currentUser.TenantId,
            ModuleNames.Core,
            nameof(ConsultantPayoutAccount),
            account.Id.ToString(),
            AuditActionType.ChangePayoutAccount,
            old is null ? null : JsonSerializer.Serialize(old),
            JsonSerializer.Serialize(new { Method = account.Method.ToString(), account.HolderName, account.BankName, account.MaskedSuffix }),
            null));
        await db.SaveChangesAsync(ct);

        // The consultant learns about every change, so an account takeover is noticed during the payout hold.
        await notifications.DispatchAsync(
            userId,
            "PAYOUT_ACCOUNT_CHANGED",
            "Payout Account Changed",
            $"Your payout account was changed to one ending in {account.MaskedSuffix}. Payouts use it from {account.UsableFromUtc(options.Value.AccountChangeHoldHours):yyyy-MM-dd HH:mm} UTC. If you did not make this change, contact support.",
            JsonSerializer.Serialize(new { maskedSuffix = account.MaskedSuffix, method = account.Method.ToString() }),
            ct);

        return Results.Ok(MapAccount(account, options.Value.AccountChangeHoldHours));
    }

    private static bool SameDetails(IFieldEncryptor encryptor, ConsultantPayoutAccount account, string details)
    {
        try
        {
            return encryptor.Decrypt(new EncryptedValue(account.EncryptedDetails, account.KeyId)) == details;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static bool InvalidRange(DateTimeOffset? from, DateTimeOffset? to)
        => from is null || to is null || to <= from || (to.Value - from.Value).TotalDays > MaxReportDays;

    private static IResult ConsultantNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("Consultant profile could not be found.", code: "CONSULTANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult StatementNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The statement could not be found.", code: "STATEMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static PayoutHoldResponse MapHold(ConsultantAccountInfo consultant, ConsultantPayoutHold? hold)
        => new(consultant.ProfileId, consultant.UserId, hold is not null, hold?.Reason, hold?.PlacedAtUtc, hold?.PlacedByUserId);

    private static LedgerEntryResponse MapEntry(ConsultantLedgerEntry e)
        => new(e.Id, e.EntryType.ToString(), e.Amount, e.CommissionPercent, e.ConsultationId, e.PaymentId, e.PayoutId, e.State.ToString(), e.AvailableAtUtc, e.CreatedAt, e.Reason);

    private static PayoutAccountResponse MapAccount(ConsultantPayoutAccount a, int holdHours)
        => new(a.Method.ToString(), a.HolderName, a.BankName, a.MaskedSuffix, a.ChangedAtUtc, a.UsableFromUtc(holdHours));

    public enum PayoutResolution
    {
        Paid,
        Failed
    }

    public sealed record SetCommissionRateRequest(decimal Percent, DateTimeOffset? EffectiveFromUtc = null, string Reason = "");

    public sealed record CommissionRateResponse(Guid Id, decimal Percent, DateTimeOffset EffectiveFromUtc, Guid? SetByUserId, string Reason, DateTimeOffset CreatedAtUtc);

    // CurrentPercent is null until the platform owner sets a rate; such a consultant cannot be paid through the app.
    public sealed record CommissionRateHistoryResponse(Guid ConsultantProfileId, Guid ConsultantUserId, decimal? CurrentPercent, IReadOnlyList<CommissionRateResponse> Rates);

    public sealed record PayoutHoldRequest(string Reason = "");

    public sealed record PayoutHoldResponse(Guid ConsultantProfileId, Guid ConsultantUserId, bool OnHold, string? Reason, DateTimeOffset? PlacedAtUtc, Guid? PlacedByUserId);

    public sealed record LedgerAdjustmentRequest(decimal Amount, string Reason = "");

    public sealed record LedgerEntryResponse(
        Guid Id,
        string EntryType,
        decimal Amount,
        decimal? CommissionPercent,
        Guid? ConsultationId,
        Guid? PaymentId,
        Guid? PayoutId,
        string State,
        DateTimeOffset? AvailableAtUtc,
        DateTimeOffset CreatedAtUtc,
        string? Reason);

    public sealed class PayoutListQuery
    {
        public string? Status { get; set; }
        public Guid? ConsultantUserId { get; set; }
        public DateTimeOffset? From { get; set; }
        public DateTimeOffset? To { get; set; }
        public int? PageNumber { get; set; }
        public int? PageSize { get; set; }
    }

    public sealed record PayoutResponse(
        Guid Id,
        Guid ConsultantUserId,
        string ConsultantName,
        DateTimeOffset PeriodStartUtc,
        DateTimeOffset PeriodEndUtc,
        decimal Amount,
        string Currency,
        string Status,
        string Method,
        string AccountMaskedSuffix,
        string? GatewayProvider,
        string? GatewayPayoutId,
        string? FailureCode,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset? PaidAtUtc,
        DateTimeOffset? FailedAtUtc,
        Guid? ResolvedByUserId,
        string? ResolutionReason);

    public sealed record ResolvePayoutRequest(PayoutResolution Outcome, string? GatewayReference = null, string Reason = "");

    public sealed record CommissionRow(string Key, string Label, int ConsultationsPaid, decimal Gross, decimal Refunded, decimal Commission);

    public sealed record CommissionReportResponse(
        DateTimeOffset FromUtc,
        DateTimeOffset ToUtc,
        string GroupBy,
        string Currency,
        decimal TotalCommission,
        PagedResult<CommissionRow> Rows);

    public sealed record PayoutStatusRow(string Status, int Count, decimal Amount);

    public sealed record PayoutsReportResponse(DateTimeOffset FromUtc, DateTimeOffset ToUtc, string Currency, IReadOnlyList<PayoutStatusRow> ByStatus);

    public sealed record ConsultantBalanceRow(
        Guid ConsultantUserId,
        string ConsultantName,
        string Currency,
        decimal PendingAmount,
        decimal AvailableAmount,
        bool OnPayoutHold,
        bool HasPayoutAccount,
        DateTimeOffset? PayoutAccountUsableFromUtc,
        decimal? CommissionPercent);

    public sealed record EarningsResponse(
        string Currency,
        decimal PendingAmount,
        decimal AvailableAmount,
        bool OnPayoutHold,
        decimal? CommissionPercent,
        decimal MinimumPayoutAmount,
        DateTimeOffset NextPayoutRunAtUtc,
        PagedResult<LedgerEntryResponse> Entries);

    public sealed record StatementResponse(
        Guid Id,
        DateTimeOffset WeekStartUtc,
        DateTimeOffset WeekEndUtc,
        int ConsultationsPaid,
        decimal Gross,
        decimal Commission,
        decimal Refunds,
        decimal Adjustments,
        decimal Net,
        string Currency,
        Guid? PayoutId,
        decimal? PayoutAmount,
        string? PayoutStatus);

    public sealed record SetPayoutAccountRequest(PayoutMethod Method, string HolderName, string AccountNumber, string? BankName = null);

    // Only the last 4 characters of the account number or wallet id are ever returned.
    public sealed record PayoutAccountResponse(
        string Method,
        string HolderName,
        string? BankName,
        string MaskedSuffix,
        DateTimeOffset ChangedAtUtc,
        DateTimeOffset UsableFromUtc);
}
