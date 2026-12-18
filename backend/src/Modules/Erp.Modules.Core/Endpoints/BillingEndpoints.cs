using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.Modules.Core.Services.Billing;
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
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Endpoints;

// Platform billing: module prices, tenant plans, subscriptions and payments recorded by the platform owner, and the
// revenue and renewal reports. SuperAdmin responses carry tenant business data only, never patient data.
public static class BillingEndpoints
{
    public const int MaxReportDays = 366;

    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization(Policies.SuperAdmin);

        admin.MapGet("/billing/module-prices", GetModulePrices)
            .WithName("GetModulePrices")
            .Produces<ModulePriceOverviewResponse>(StatusCodes.Status200OK);

        admin.MapGet("/billing/module-prices/history", GetModulePriceHistory)
            .WithName("GetModulePriceHistory")
            .Produces<PagedResult<ModulePriceResponse>>(StatusCodes.Status200OK);

        admin.MapPost("/billing/module-prices", SetModulePrice)
            .WithName("SetModulePrice")
            .WithErrorCodes("INVALID_AMOUNT", "DUPLICATE_RESOURCE")
            .Produces<ModulePriceResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapGet("/billing/plans", GetPlans)
            .WithName("GetTenantPlans")
            .Produces<PagedResult<TenantPlanResponse>>(StatusCodes.Status200OK);

        admin.MapPost("/billing/plans", CreatePlan)
            .WithName("CreateTenantPlan")
            .WithErrorCodes("DUPLICATE_RESOURCE")
            .Produces<TenantPlanResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapPut("/billing/plans/{planId:guid}", UpdatePlan)
            .WithName("UpdateTenantPlan")
            .WithErrorCodes("PLAN_NOT_FOUND")
            .Produces<TenantPlanResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        admin.MapPut("/tenants/{tenantId:guid}/plan", ChangeTenantPlan)
            .WithName("ChangeTenantPlan")
            .WithErrorCodes("TENANT_NOT_FOUND", "PLAN_NOT_FOUND")
            .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapGet("/tenants/{tenantId:guid}/subscription", GetTenantSubscription)
            .WithName("AdminGetTenantSubscription")
            .WithErrorCodes("TENANT_NOT_FOUND")
            .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        admin.MapGet("/tenants/{tenantId:guid}/subscription/payments", GetTenantPayments)
            .WithName("AdminGetTenantSubscriptionPayments")
            .WithErrorCodes("TENANT_NOT_FOUND")
            .Produces<PagedResult<SubscriptionPaymentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        admin.MapPost("/tenants/{tenantId:guid}/subscription/payments", RecordPayment)
            .WithName("RecordSubscriptionPayment")
            .WithErrorCodes("TENANT_NOT_FOUND", "INVALID_AMOUNT", "DUPLICATE_RESOURCE", "MODULE_PRICE_NOT_SET", "MODULE_NOT_AVAILABLE", "MODULE_DEPENDENCY_MISSING")
            .Produces<RecordSubscriptionPaymentResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapPost("/tenants/{tenantId:guid}/subscription/payments/{paymentId:guid}/void", VoidPayment)
            .WithName("VoidSubscriptionPayment")
            .WithErrorCodes("TENANT_NOT_FOUND", "SUBSCRIPTION_PAYMENT_NOT_FOUND", "PAYMENT_ALREADY_VOIDED")
            .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapPost("/tenants/{tenantId:guid}/subscription/suspend", SuspendSubscription)
            .WithName("SuspendTenantSubscription")
            .WithErrorCodes("TENANT_NOT_FOUND")
            .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapPost("/tenants/{tenantId:guid}/subscription/resume", ResumeSubscription)
            .WithName("ResumeTenantSubscription")
            .WithErrorCodes("TENANT_NOT_FOUND")
            .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapPost("/tenants/{tenantId:guid}/subscription/modules/{module}/remove", RemoveModule)
            .WithName("RemoveTenantModule")
            .WithErrorCodes("TENANT_NOT_FOUND", "MODULE_NOT_SUBSCRIBED")
            .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapGet("/billing/reports/revenue", GetRevenueReport)
            .WithName("GetSubscriptionRevenueReport")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<RevenueReportResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        admin.MapGet("/billing/reports/expected-income", GetExpectedIncomeReport)
            .WithName("GetExpectedIncomeReport")
            .Produces<ExpectedIncomeResponse>(StatusCodes.Status200OK);

        admin.MapGet("/billing/reports/renewals", GetRenewalsReport)
            .WithName("GetUpcomingRenewalsReport")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<PagedResult<RenewalRow>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        admin.MapGet("/billing/reports/overdue", GetOverdueReport)
            .WithName("GetOverdueModulesReport")
            .Produces<PagedResult<RenewalRow>>(StatusCodes.Status200OK);

        var tenant = app.MapGroup("/api/tenant/subscription").RequireAuthorization(Policies.TenantAdmin);

        tenant.MapGet("/", GetOwnSubscription)
            .WithName("GetOwnTenantSubscription")
            .WithErrorCodes("TENANT_REQUIRED", "TENANT_NOT_FOUND")
            .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        tenant.MapGet("/payments", GetOwnPayments)
            .WithName("GetOwnTenantSubscriptionPayments")
            .WithErrorCodes("TENANT_REQUIRED")
            .Produces<PagedResult<SubscriptionPaymentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<IResult> GetModulePrices(CoreDbContext db, PaymentOptions payments, CancellationToken ct)
    {
        var current = await db.ModulePrices.AsNoTracking()
            .Where(p => p.EffectiveToUtc == null)
            .Select(p => new ModulePriceResponse(p.Id, p.ModuleName, p.BillingPeriod.ToString(), p.Amount, p.EffectiveFromUtc, p.EffectiveToUtc))
            .ToListAsync(ct);

        var modules = ModuleCatalog.Modules
            .Select(m => new ModuleCatalogEntryResponse(
                m.Name,
                m.Requires,
                m.AllowedTenantTypes.Select(t => t.ToString()).ToList(),
                m.IsBuilt,
                current.FirstOrDefault(p => p.Module == m.Name && p.BillingPeriod == nameof(BillingPeriod.Monthly)),
                current.FirstOrDefault(p => p.Module == m.Name && p.BillingPeriod == nameof(BillingPeriod.Yearly))))
            .ToList();

        return Results.Ok(new ModulePriceOverviewResponse(payments.Currency, modules));
    }

    private static async Task<IResult> GetModulePriceHistory(
        [AsParameters] OptionalPaging paging,
        string? module,
        BillingPeriod? billingPeriod,
        CoreDbContext db,
        CancellationToken ct)
    {
        var query = db.ModulePrices.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(module))
            query = query.Where(p => p.ModuleName == module.Trim());
        if (billingPeriod.HasValue)
            query = query.Where(p => p.BillingPeriod == billingPeriod.Value);

        var page = await query
            .OrderByDescending(p => p.EffectiveFromUtc)
            .ThenBy(p => p.ModuleName)
            .Select(p => new ModulePriceResponse(p.Id, p.ModuleName, p.BillingPeriod.ToString(), p.Amount, p.EffectiveFromUtc, p.EffectiveToUtc))
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(page);
    }

    private static async Task<IResult> SetModulePrice(
        SetModulePriceRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var module = ModuleCatalog.Find(request.Module)!.Name;
        var now = DateTimeOffset.UtcNow;
        var amount = decimal.Round(request.Amount, 2);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var current = await db.ModulePrices
            .Where(p => p.ModuleName == module && p.EffectiveToUtc == null)
            .ToListAsync(ct);

        var otherPeriod = request.BillingPeriod == BillingPeriod.Monthly ? BillingPeriod.Yearly : BillingPeriod.Monthly;
        var other = current.FirstOrDefault(p => p.BillingPeriod == otherPeriod);
        var monthly = request.BillingPeriod == BillingPeriod.Monthly ? amount : other?.Amount;
        var yearly = request.BillingPeriod == BillingPeriod.Yearly ? amount : other?.Amount;
        if (monthly.HasValue && yearly.HasValue && yearly.Value >= monthly.Value * 12)
            return Results.BadRequest(ErrorResponse.BadRequest("A yearly price must be lower than 12 monthly prices.", code: "INVALID_AMOUNT", traceId: httpContext.TraceIdentifier));

        var previous = current.FirstOrDefault(p => p.BillingPeriod == request.BillingPeriod);
        previous?.Close(now);
        // The closed row is written first, so the one-current-price index never sees two open rows.
        await db.SaveChangesAsync(ct);

        var price = ModulePrice.Create(module, request.BillingPeriod, amount, currentUser.UserId ?? Guid.Empty, now);
        db.ModulePrices.Add(price);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            null,
            ModuleNames.Core,
            nameof(ModulePrice),
            price.Id.ToString(),
            AuditActionType.ChangeModulePrice,
            previous is null ? null : JsonSerializer.Serialize(new { Module = module, BillingPeriod = request.BillingPeriod.ToString(), previous.Amount }),
            JsonSerializer.Serialize(new { Module = module, BillingPeriod = request.BillingPeriod.ToString(), Amount = amount }),
            request.Reason.Trim()));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Results.Created(
            $"/api/v1/admin/billing/module-prices/history?module={module}",
            new ModulePriceResponse(price.Id, price.ModuleName, price.BillingPeriod.ToString(), price.Amount, price.EffectiveFromUtc, price.EffectiveToUtc));
    }

    private static async Task<IResult> GetPlans(
        [AsParameters] OptionalPaging paging,
        CoreDbContext db,
        IOptions<MediaOptions> media,
        IOptions<ApiRateLimitOptions> rateLimits,
        CancellationToken ct)
    {
        var page = await db.TenantPlans.AsNoTracking()
            .OrderBy(p => p.Code)
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(PagedResult<TenantPlanResponse>.Create(
            page.Items.Select(p => MapPlan(p, media.Value, rateLimits.Value)).ToList(), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> CreatePlan(
        CreateTenantPlanRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BillingCache cache,
        IOptions<MediaOptions> media,
        IOptions<ApiRateLimitOptions> rateLimits,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var code = request.Code.Trim();
        if (await db.TenantPlans.AnyAsync(p => p.Code.ToLower() == code.ToLower(), ct))
            return Results.Conflict(ErrorResponse.Conflict("A plan with this code already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.IsDefault)
            await ClearDefaultPlanAsync(db, now, ct);

        var plan = TenantPlan.Create(Guid.NewGuid(), code, request.Name.Trim(), now);
        plan.Update(request.Name.Trim(), request.StorageQuotaBytes, request.UploadsPerMinutePerTenant, request.UploadsPerMinutePerUser,
            request.MaxBranches, request.MaxActiveStaff, request.MaxBeds, request.ApiRequestsPerMinute, now);
        plan.SetDefault(request.IsDefault, now);
        db.TenantPlans.Add(plan);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, null, ModuleNames.Core, nameof(TenantPlan), plan.Id.ToString(), AuditActionType.CreateTenantPlan,
            null, JsonSerializer.Serialize(MapPlan(plan, media.Value, rateLimits.Value)), request.Reason?.Trim()));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        cache.EvictPlans();

        return Results.Created($"/api/v1/admin/billing/plans/{plan.Id}", MapPlan(plan, media.Value, rateLimits.Value));
    }

    private static async Task<IResult> UpdatePlan(
        Guid planId,
        UpdateTenantPlanRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BillingCache cache,
        IOptions<MediaOptions> media,
        IOptions<ApiRateLimitOptions> rateLimits,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var plan = await db.TenantPlans.FirstOrDefaultAsync(p => p.Id == planId, ct);
        if (plan is null)
            return PlanNotFound(httpContext);

        var now = DateTimeOffset.UtcNow;
        var oldJson = JsonSerializer.Serialize(MapPlan(plan, media.Value, rateLimits.Value));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.IsDefault && !plan.IsDefault)
            await ClearDefaultPlanAsync(db, now, ct);

        plan.Update(request.Name.Trim(), request.StorageQuotaBytes, request.UploadsPerMinutePerTenant, request.UploadsPerMinutePerUser,
            request.MaxBranches, request.MaxActiveStaff, request.MaxBeds, request.ApiRequestsPerMinute, now);
        plan.SetDefault(request.IsDefault, now);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, null, ModuleNames.Core, nameof(TenantPlan), plan.Id.ToString(), AuditActionType.UpdateTenantPlan,
            oldJson, JsonSerializer.Serialize(MapPlan(plan, media.Value, rateLimits.Value)), request.Reason?.Trim()));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        cache.EvictPlans();

        return Results.Ok(MapPlan(plan, media.Value, rateLimits.Value));
    }

    private static async Task ClearDefaultPlanAsync(CoreDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        foreach (var previous in await db.TenantPlans.Where(p => p.IsDefault).ToListAsync(ct))
            previous.SetDefault(false, now);
        await db.SaveChangesAsync(ct);
    }

    private static async Task<IResult> ChangeTenantPlan(
        Guid tenantId,
        ChangeTenantPlanRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BillingCache cache,
        IIntegrationEventDispatcher events,
        IOptions<BillingOptions> billing,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var subscription = await TenantSubscriptionQueries.LoadTrackedAsync(db, tenantId, ct);
        if (subscription is null)
            return TenantNotFound(httpContext);

        var plan = await db.TenantPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PlanId, ct);
        if (plan is null)
            return PlanNotFound(httpContext);

        var now = DateTimeOffset.UtcNow;
        var oldPlanId = subscription.PlanId;
        subscription.ChangePlan(plan.Id, now);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(TenantSubscription), subscription.Id.ToString(), AuditActionType.ChangeTenantPlan,
            JsonSerializer.Serialize(new { PlanId = oldPlanId }), JsonSerializer.Serialize(new { PlanId = plan.Id, plan.Code }), request.Reason.Trim()));
        return await CommitChangeAsync(db, cache, events, subscription, TenantModuleChangeKinds.PlanChanged, request.Reason, billing.Value, payments, now, ct);
    }

    private static async Task<IResult> GetTenantSubscription(
        Guid tenantId,
        CoreDbContext db,
        IOptions<BillingOptions> billing,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var response = await BuildSubscriptionResponseAsync(db, tenantId, billing.Value, payments.Currency, DateTimeOffset.UtcNow, ct);
        return response is null ? TenantNotFound(httpContext) : Results.Ok(response);
    }

    private static async Task<IResult> GetTenantPayments(
        Guid tenantId,
        [AsParameters] OptionalPaging paging,
        CoreDbContext db,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId, ct))
            return TenantNotFound(httpContext);

        return Results.Ok(await ListPaymentsAsync(db, tenantId, paging, payments.Currency, includeInternalNotes: true, ct));
    }

    private static async Task<IResult> RecordPayment(
        Guid tenantId,
        RecordSubscriptionPaymentRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BillingCache cache,
        IIntegrationEventDispatcher events,
        IOptions<BillingOptions> billing,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var subscription = tenant is null ? null : await TenantSubscriptionQueries.LoadTrackedAsync(db, tenantId, ct);
        if (tenant is null || subscription is null)
            return TenantNotFound(httpContext);

        var paymentId = request.Id ?? Guid.NewGuid();
        if (await db.SubscriptionPayments.IgnoreQueryFilters().AnyAsync(p => p.Id == paymentId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A payment with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        var modules = request.Lines.Select(l => ModuleCatalog.Find(l.Module)!.Name).ToList();
        var prices = await db.ModulePrices.AsNoTracking()
            .Where(p => p.EffectiveToUtc == null && modules.Contains(p.ModuleName))
            .ToListAsync(ct);

        var inputs = new List<PaymentLineInput>();
        foreach (var line in request.Lines)
        {
            var module = ModuleCatalog.Find(line.Module)!.Name;
            var price = prices.FirstOrDefault(p => p.ModuleName == module && p.BillingPeriod == line.BillingPeriod);
            if (price is null)
            {
                return Results.Conflict(ErrorResponse.Conflict(
                    $"No current {line.BillingPeriod} price is set for {module}.", code: "MODULE_PRICE_NOT_SET", traceId: httpContext.TraceIdentifier));
            }

            var listAmount = decimal.Round(price.Amount * line.PeriodsCount, 2);
            var agreed = ResolveAgreedAmount(listAmount, line.DiscountAmount, line.AgreedAmount);
            if (agreed is null)
            {
                return Results.BadRequest(ErrorResponse.BadRequest(
                    $"The discount and agreed amount of {module} do not match its list amount of {listAmount:0.00}.", code: "INVALID_AMOUNT", traceId: httpContext.TraceIdentifier));
            }

            inputs.Add(new PaymentLineInput(module, line.BillingPeriod, line.PeriodsCount, listAmount, agreed.Value));
        }

        var now = DateTimeOffset.UtcNow;
        var payment = subscription.RecordPayment(
            paymentId,
            tenant.TenantType,
            request.AmountReceived,
            request.Method,
            request.ReceivedAtUtc,
            request.Reference?.Trim(),
            request.Notes?.Trim(),
            inputs,
            currentUser.UserId ?? Guid.Empty,
            now,
            billing.Value.GraceDays);
        db.SubscriptionPayments.Add(payment);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenantId,
            ModuleNames.Core,
            nameof(SubscriptionPayment),
            payment.Id.ToString(),
            AuditActionType.RecordSubscriptionPayment,
            null,
            JsonSerializer.Serialize(new
            {
                payment.AmountReceived,
                Currency = payments.Currency,
                Method = payment.Method.ToString(),
                payment.ReceivedAtUtc,
                Lines = payment.Lines.Select(l => new { l.ModuleName, BillingPeriod = l.BillingPeriod.ToString(), l.PeriodsCount, l.ListAmount, l.DiscountAmount, l.AgreedAmount, l.CoversFromUtc, l.CoversToUtc })
            }),
            request.Reason?.Trim()));

        var subscriptionResponse = await CommitAsync(db, cache, events, subscription, TenantModuleChangeKinds.PaymentRecorded, request.Reason, billing.Value, payments.Currency, now, ct);
        return Results.Created(
            $"/api/v1/admin/tenants/{tenantId}/subscription/payments",
            new RecordSubscriptionPaymentResponse(MapPayment(payment, payments.Currency, includeInternalNotes: true), subscriptionResponse));
    }

    // Null when the given discount and agreed amount contradict each other or the list amount.
    private static decimal? ResolveAgreedAmount(decimal listAmount, decimal? discountAmount, decimal? agreedAmount)
    {
        if (agreedAmount.HasValue)
        {
            var agreed = decimal.Round(agreedAmount.Value, 2);
            return discountAmount.HasValue && decimal.Round(listAmount - discountAmount.Value, 2) != agreed ? null : agreed;
        }

        if (discountAmount.HasValue)
            return discountAmount.Value > listAmount ? null : decimal.Round(listAmount - discountAmount.Value, 2);

        return listAmount;
    }

    private static async Task<IResult> VoidPayment(
        Guid tenantId,
        Guid paymentId,
        SubscriptionReasonRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BillingCache cache,
        IIntegrationEventDispatcher events,
        IOptions<BillingOptions> billing,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var subscription = await TenantSubscriptionQueries.LoadTrackedAsync(db, tenantId, ct);
        if (subscription is null)
            return TenantNotFound(httpContext);

        var payment = await db.SubscriptionPayments.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == paymentId && p.TenantId == tenantId, ct);
        if (payment is null)
        {
            return Results.NotFound(ErrorResponse.NotFound(
                "The subscription payment could not be found.", code: "SUBSCRIPTION_PAYMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        }

        var modules = payment.Lines.Select(l => l.ModuleName).Distinct().ToList();
        var otherLines = await (
                from l in db.SubscriptionPaymentLines.AsNoTracking()
                join p in db.SubscriptionPayments.AsNoTracking() on l.SubscriptionPaymentId equals p.Id
                where p.TenantId == tenantId && p.Id != paymentId && p.Status == SubscriptionPaymentStatus.Recorded && modules.Contains(l.ModuleName)
                select l)
            .ToListAsync(ct);

        var now = DateTimeOffset.UtcNow;
        subscription.VoidPayment(payment, otherLines, request.Reason.Trim(), currentUser.UserId ?? Guid.Empty, now, billing.Value.GraceDays);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(SubscriptionPayment), payment.Id.ToString(), AuditActionType.VoidSubscriptionPayment,
            JsonSerializer.Serialize(new { Status = nameof(SubscriptionPaymentStatus.Recorded), payment.AmountReceived }),
            JsonSerializer.Serialize(new { Status = payment.Status.ToString(), payment.AmountReceived }),
            request.Reason.Trim()));
        return await CommitChangeAsync(db, cache, events, subscription, TenantModuleChangeKinds.PaymentVoided, request.Reason, billing.Value, payments, now, ct);
    }

    private static Task<IResult> SuspendSubscription(
        Guid tenantId, SubscriptionReasonRequest request, ICurrentUserService currentUser, CoreDbContext db, BillingCache cache,
        IIntegrationEventDispatcher events, IOptions<BillingOptions> billing, PaymentOptions payments, HttpContext httpContext, CancellationToken ct)
        => ChangeSubscriptionAsync(tenantId, request.Reason, AuditActionType.SuspendTenantSubscription, TenantModuleChangeKinds.Suspended,
            (s, now) => s.Suspend(now, billing.Value.GraceDays), currentUser, db, cache, events, billing.Value, payments, httpContext, ct);

    private static Task<IResult> ResumeSubscription(
        Guid tenantId, SubscriptionReasonRequest request, ICurrentUserService currentUser, CoreDbContext db, BillingCache cache,
        IIntegrationEventDispatcher events, IOptions<BillingOptions> billing, PaymentOptions payments, HttpContext httpContext, CancellationToken ct)
        => ChangeSubscriptionAsync(tenantId, request.Reason, AuditActionType.ResumeTenantSubscription, TenantModuleChangeKinds.Resumed,
            (s, now) => s.Resume(now, billing.Value.GraceDays), currentUser, db, cache, events, billing.Value, payments, httpContext, ct);

    private static Task<IResult> RemoveModule(
        Guid tenantId, string module, SubscriptionReasonRequest request, ICurrentUserService currentUser, CoreDbContext db, BillingCache cache,
        IIntegrationEventDispatcher events, IOptions<BillingOptions> billing, PaymentOptions payments, HttpContext httpContext, CancellationToken ct)
        => ChangeSubscriptionAsync(tenantId, request.Reason, AuditActionType.RemoveTenantModule, TenantModuleChangeKinds.ModuleRemoved,
            (s, now) => s.RemoveModule(module, now), currentUser, db, cache, events, billing.Value, payments, httpContext, ct);

    private static async Task<IResult> ChangeSubscriptionAsync(
        Guid tenantId,
        string reason,
        AuditActionType action,
        string changeKind,
        Action<TenantSubscription, DateTimeOffset> change,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BillingCache cache,
        IIntegrationEventDispatcher events,
        BillingOptions billing,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var subscription = await TenantSubscriptionQueries.LoadTrackedAsync(db, tenantId, ct);
        if (subscription is null)
            return TenantNotFound(httpContext);

        var now = DateTimeOffset.UtcNow;
        var oldJson = JsonSerializer.Serialize(new { subscription.IsSuspended, Modules = subscription.Snapshot() });
        change(subscription, now);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(TenantSubscription), subscription.Id.ToString(), action,
            oldJson, JsonSerializer.Serialize(new { subscription.IsSuspended, Modules = subscription.Snapshot() }), reason.Trim()));
        return await CommitChangeAsync(db, cache, events, subscription, changeKind, reason, billing, payments, now, ct);
    }

    private static async Task<IResult> CommitChangeAsync(
        CoreDbContext db,
        BillingCache cache,
        IIntegrationEventDispatcher events,
        TenantSubscription subscription,
        string changeKind,
        string? reason,
        BillingOptions billing,
        PaymentOptions payments,
        DateTimeOffset now,
        CancellationToken ct)
        => Results.Ok(await CommitAsync(db, cache, events, subscription, changeKind, reason, billing, payments.Currency, now, ct));

    // Saves the change with its outbox event, evicts this instance's access cache and returns the updated subscription.
    internal static async Task<TenantSubscriptionResponse> CommitAsync(
        CoreDbContext db,
        BillingCache cache,
        IIntegrationEventDispatcher events,
        TenantSubscription subscription,
        string changeKind,
        string? reason,
        BillingOptions billing,
        string currency,
        DateTimeOffset now,
        CancellationToken ct)
    {
        db.AddIntegrationEvent(new TenantModulesChangedIntegrationEvent(subscription.TenantId, changeKind, subscription.Snapshot(), reason?.Trim(), now));
        await db.SaveChangesAsync(ct);
        cache.EvictTenant(subscription.TenantId);
        await events.FlushPendingAsync(ct);

        return (await BuildSubscriptionResponseAsync(db, subscription.TenantId, billing, currency, now, ct))!;
    }

    private static async Task<IResult> GetRevenueReport(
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
        if (from is null || to is null || to <= from || (to.Value - from.Value).TotalDays > MaxReportDays || grouping is not ("month" or "tenant" or "module"))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                $"from and to are required, to must be after from, the range is at most {MaxReportDays} days, and groupBy is month, tenant or module.",
                code: "INVALID_DATE_RANGE",
                traceId: httpContext.TraceIdentifier));
        }

        var start = from.Value.ToUniversalTime();
        var end = to.Value.ToUniversalTime();
        var recorded = db.SubscriptionPayments.AsNoTracking()
            .Where(p => p.Status == SubscriptionPaymentStatus.Recorded && p.ReceivedAtUtc >= start && p.ReceivedAtUtc < end);

        var total = await recorded.SumAsync(p => (decimal?)p.AmountReceived, ct) ?? 0m;

        IQueryable<RevenueRow> rows = grouping switch
        {
            "tenant" => from p in recorded
                        join t in db.Tenants.AsNoTracking() on p.TenantId equals t.Id
                        group p by new { p.TenantId, t.Name } into g
                        orderby g.Sum(x => x.AmountReceived) descending, g.Key.Name
                        select new RevenueRow(g.Key.TenantId.ToString(), g.Key.Name, g.Sum(x => x.AmountReceived), g.Count()),
            "module" => from l in db.SubscriptionPaymentLines.AsNoTracking()
                        join p in recorded on l.SubscriptionPaymentId equals p.Id
                        group l by l.ModuleName into g
                        orderby g.Sum(x => x.AgreedAmount) descending, g.Key
                        select new RevenueRow(g.Key, g.Key, g.Sum(x => x.AgreedAmount), g.Count()),
            _ => from p in recorded
                 group p by new { p.ReceivedAtUtc.Year, p.ReceivedAtUtc.Month } into g
                 orderby g.Key.Year, g.Key.Month
                 select new RevenueRow(
                     g.Key.Year.ToString() + "-" + (g.Key.Month < 10 ? "0" : "") + g.Key.Month.ToString(),
                     g.Key.Year.ToString() + "-" + (g.Key.Month < 10 ? "0" : "") + g.Key.Month.ToString(),
                     g.Sum(x => x.AmountReceived),
                     g.Count())
        };

        var page = await rows.ToPagedResultAsync(paging, ct);
        return Results.Ok(new RevenueReportResponse(start, end, grouping, payments.Currency, total, page));
    }

    private static async Task<IResult> GetExpectedIncomeReport(
        [AsParameters] OptionalPaging paging,
        CoreDbContext db,
        IOptions<BillingOptions> billing,
        PaymentOptions payments,
        CancellationToken ct)
    {
        var usable = UsableModuleIncome(db, DateTimeOffset.UtcNow, billing.Value.GraceDays);

        var grouped = await usable
            .Where(x => x.AgreedPrice != null)
            .GroupBy(x => x.ModuleName)
            .Select(g => new { Module = g.Key, Tenants = g.Count(), Monthly = g.Sum(x => x.Monthly) ?? 0m })
            .OrderBy(x => x.Module)
            .ToListAsync(ct);
        var byModule = grouped.Select(g => new ExpectedIncomeByModule(g.Module, g.Tenants, g.Monthly)).ToList();

        var unpriced = await usable
            .Where(x => x.AgreedPrice == null)
            .OrderBy(x => x.TenantName)
            .ThenBy(x => x.ModuleName)
            .Select(x => new UnpricedModuleRow(x.TenantId, x.TenantName, x.ModuleName))
            .ToPagedResultAsync(paging, ct);

        var rounded = byModule.Select(m => m with { MonthlyAmount = decimal.Round(m.MonthlyAmount, 2) }).ToList();
        return Results.Ok(new ExpectedIncomeResponse(payments.Currency, rounded.Sum(m => m.MonthlyAmount), rounded, unpriced));
    }

    // Expected monthly income in the platform currency (yearly agreed prices count as one twelfth), the console headline.
    internal static async Task<decimal> ExpectedMonthlyTotalAsync(CoreDbContext db, DateTimeOffset now, int graceDays, CancellationToken ct)
    {
        var perModule = await UsableModuleIncome(db, now, graceDays)
            .Where(x => x.AgreedPrice != null)
            .GroupBy(x => x.ModuleName)
            .Select(g => g.Sum(x => x.Monthly) ?? 0m)
            .ToListAsync(ct);
        return perModule.Sum(m => decimal.Round(m, 2));
    }

    private sealed class UsableModuleIncomeRow
    {
        public Guid TenantId { get; init; }
        public string TenantName { get; init; } = default!;
        public string ModuleName { get; init; } = default!;
        public decimal? AgreedPrice { get; init; }
        public decimal? Monthly { get; init; }
    }

    // Modules that can be used now (active, or past due inside the grace period) of subscriptions that are not suspended.
    private static IQueryable<UsableModuleIncomeRow> UsableModuleIncome(CoreDbContext db, DateTimeOffset now, int graceDays)
    {
        var endOfGrace = now.AddDays(-graceDays);
        return
            from m in db.TenantSubscriptionModules.AsNoTracking()
            join s in db.TenantSubscriptions.AsNoTracking() on m.TenantSubscriptionId equals s.Id
            join t in db.Tenants.AsNoTracking() on s.TenantId equals t.Id
            where !s.IsSuspended &&
                  (m.State == SubscriptionModuleState.Active || m.State == SubscriptionModuleState.PastDue) &&
                  ((m.PaidThroughUtc == null && m.IsLegacyOpenEnded) || m.PaidThroughUtc > endOfGrace)
            select new UsableModuleIncomeRow
            {
                TenantId = s.TenantId,
                TenantName = t.Name,
                ModuleName = m.ModuleName,
                AgreedPrice = m.AgreedPrice,
                Monthly = m.BillingPeriod == BillingPeriod.Yearly ? m.AgreedPrice / 12m : m.AgreedPrice
            };
    }

    private static async Task<IResult> GetRenewalsReport(
        int? withinDays,
        [AsParameters] OptionalPaging paging,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var days = withinDays ?? 30;
        if (days is < 1 or > MaxReportDays)
            return Results.BadRequest(ErrorResponse.BadRequest($"withinDays must be between 1 and {MaxReportDays}.", code: "INVALID_DATE_RANGE", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var horizon = now.AddDays(days);
        var page = await ModuleRows(db)
            .Where(x => x.State == SubscriptionModuleState.Active && x.PaidThroughUtc != null && x.PaidThroughUtc > now && x.PaidThroughUtc <= horizon)
            .OrderBy(x => x.PaidThroughUtc)
            .ThenBy(x => x.TenantName)
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(MapRenewalPage(page, now));
    }

    private static async Task<IResult> GetOverdueReport(
        [AsParameters] OptionalPaging paging,
        CoreDbContext db,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var page = await ModuleRows(db)
            .Where(x => (x.State == SubscriptionModuleState.Active || x.State == SubscriptionModuleState.PastDue || x.State == SubscriptionModuleState.Expired) &&
                        x.PaidThroughUtc != null && x.PaidThroughUtc <= now)
            .OrderBy(x => x.PaidThroughUtc)
            .ThenBy(x => x.TenantName)
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(MapRenewalPage(page, now));
    }

    private sealed class ModuleReportRow
    {
        public Guid TenantId { get; init; }
        public string TenantName { get; init; } = default!;
        public string Module { get; init; } = default!;
        public SubscriptionModuleState State { get; init; }
        public DateTimeOffset? PaidThroughUtc { get; init; }
        public decimal? AgreedPrice { get; init; }
        public BillingPeriod? BillingPeriod { get; init; }
    }

    private static IQueryable<ModuleReportRow> ModuleRows(CoreDbContext db)
        => from m in db.TenantSubscriptionModules.AsNoTracking()
           join s in db.TenantSubscriptions.AsNoTracking() on m.TenantSubscriptionId equals s.Id
           join t in db.Tenants.AsNoTracking() on s.TenantId equals t.Id
           select new ModuleReportRow
           {
               TenantId = s.TenantId,
               TenantName = t.Name,
               Module = m.ModuleName,
               State = m.State,
               PaidThroughUtc = m.PaidThroughUtc,
               AgreedPrice = m.AgreedPrice,
               BillingPeriod = m.BillingPeriod
           };

    private static PagedResult<RenewalRow> MapRenewalPage(PagedResult<ModuleReportRow> page, DateTimeOffset now)
        => PagedResult<RenewalRow>.Create(
            page.Items.Select(x => new RenewalRow(
                x.TenantId,
                x.TenantName,
                x.Module,
                x.State.ToString(),
                x.PaidThroughUtc,
                x.PaidThroughUtc is { } paidThrough ? (int)Math.Floor((paidThrough - now).TotalDays) : null,
                x.AgreedPrice,
                x.BillingPeriod?.ToString())).ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize);

    private static async Task<IResult> GetOwnSubscription(
        ICurrentUserService currentUser,
        CoreDbContext db,
        IOptions<BillingOptions> billing,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId)
            return TenantRequired(httpContext);

        var response = await BuildSubscriptionResponseAsync(db, tenantId, billing.Value, payments.Currency, DateTimeOffset.UtcNow, ct);
        return response is null ? TenantNotFound(httpContext) : Results.Ok(response);
    }

    private static async Task<IResult> GetOwnPayments(
        [AsParameters] OptionalPaging paging,
        ICurrentUserService currentUser,
        CoreDbContext db,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId)
            return TenantRequired(httpContext);

        return Results.Ok(await ListPaymentsAsync(db, tenantId, paging, payments.Currency, includeInternalNotes: false, ct));
    }

    internal static async Task<PagedResult<SubscriptionPaymentResponse>> ListPaymentsAsync(
        CoreDbContext db, Guid tenantId, PagedRequest paging, string currency, bool includeInternalNotes, CancellationToken ct)
    {
        var page = await db.SubscriptionPayments.AsNoTracking()
            .Include(p => p.Lines)
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.ReceivedAtUtc)
            .ThenByDescending(p => p.Id)
            .ToPagedResultAsync(paging, ct);
        return PagedResult<SubscriptionPaymentResponse>.Create(
            page.Items.Select(p => MapPayment(p, currency, includeInternalNotes)).ToList(), page.TotalCount, page.PageNumber, page.PageSize);
    }

    internal static async Task<TenantSubscriptionResponse?> BuildSubscriptionResponseAsync(
        CoreDbContext db, Guid tenantId, BillingOptions billing, string currency, DateTimeOffset now, CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var subscription = tenant is null
            ? null
            : await db.TenantSubscriptions.AsNoTracking().Include(s => s.Modules).FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (tenant is null || subscription is null)
            return null;

        var plan = await db.TenantPlans.AsNoTracking().FirstAsync(p => p.Id == subscription.PlanId, ct);
        var grace = billing.GraceDays;
        return new TenantSubscriptionResponse(
            tenant.Id,
            tenant.Name,
            tenant.TenantType.ToString(),
            new TenantPlanSummary(plan.Id, plan.Code, plan.Name),
            subscription.SummaryStatus(now, grace),
            subscription.IsSuspended,
            subscription.EarliestPaidThroughUtc(),
            grace,
            currency,
            subscription.Modules
                .OrderBy(m => m.ModuleName)
                .Select(m => new SubscriptionModuleResponse(
                    m.ModuleName,
                    m.State.ToString(),
                    m.AccessAt(now, grace).ToString(),
                    m.BillingPeriod?.ToString(),
                    m.ListPrice,
                    m.AgreedPrice,
                    m.PaidThroughUtc,
                    m.PaidThroughUtc?.AddDays(grace),
                    m.IsLegacyOpenEnded,
                    m.ActivatedAtUtc,
                    m.RemovedAtUtc))
                .ToList());
    }

    private static SubscriptionPaymentResponse MapPayment(SubscriptionPayment p, string currency, bool includeInternalNotes) => new(
        p.Id,
        p.TenantId,
        p.AmountReceived,
        currency,
        p.Method.ToString(),
        p.ReceivedAtUtc,
        p.Reference,
        includeInternalNotes ? p.Notes : null,
        p.Status.ToString(),
        p.VoidReason,
        p.VoidedAtUtc,
        p.CreatedAt,
        p.Lines
            .OrderBy(l => l.ModuleName)
            .Select(l => new SubscriptionPaymentLineResponse(
                l.ModuleName, l.BillingPeriod.ToString(), l.PeriodsCount, l.ListAmount, l.DiscountAmount, l.AgreedAmount, l.CoversFromUtc, l.CoversToUtc))
            .ToList());

    private static TenantPlanResponse MapPlan(TenantPlan p, MediaOptions media, ApiRateLimitOptions rateLimits) => new(
        p.Id,
        p.Code,
        p.Name,
        p.StorageQuotaBytes,
        p.UploadsPerMinutePerTenant,
        p.UploadsPerMinutePerUser,
        p.MaxBranches,
        p.MaxActiveStaff,
        p.MaxBeds,
        p.IsDefault,
        p.StorageQuotaBytes ?? media.PartitionQuotaBytes,
        p.UploadsPerMinutePerTenant ?? media.UploadRequestsPerMinutePerPartition,
        p.UploadsPerMinutePerUser ?? media.UploadRequestsPerMinutePerUser,
        p.ApiRequestsPerMinute,
        p.ApiRequestsPerMinute ?? rateLimits.TenantRequestsPerMinute);

    private static IResult TenantNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult PlanNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The plan could not be found.", code: "PLAN_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult TenantRequired(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest("Your account is not linked to a tenant.", code: "TENANT_REQUIRED", traceId: httpContext.TraceIdentifier));

    public sealed record ModulePriceResponse(Guid Id, string Module, string BillingPeriod, decimal Amount, DateTimeOffset EffectiveFromUtc, DateTimeOffset? EffectiveToUtc);

    public sealed record ModuleCatalogEntryResponse(
        string Name,
        IReadOnlyList<string> Requires,
        IReadOnlyList<string> AllowedTenantTypes,
        bool IsBuilt,
        ModulePriceResponse? CurrentMonthly,
        ModulePriceResponse? CurrentYearly);

    public sealed record ModulePriceOverviewResponse(string Currency, IReadOnlyList<ModuleCatalogEntryResponse> Modules);

    public sealed record SetModulePriceRequest(string Module, BillingPeriod BillingPeriod, decimal Amount, string Reason = "");

    // Empty limits use the platform defaults (Media:*); Effective* show the values in force.
    public sealed record TenantPlanResponse(
        Guid Id,
        string Code,
        string Name,
        long? StorageQuotaBytes,
        int? UploadsPerMinutePerTenant,
        int? UploadsPerMinutePerUser,
        int? MaxBranches,
        int? MaxActiveStaff,
        int? MaxBeds,
        bool IsDefault,
        long EffectiveStorageQuotaBytes,
        int EffectiveUploadsPerMinutePerTenant,
        int EffectiveUploadsPerMinutePerUser,
        int? ApiRequestsPerMinute,
        int EffectiveApiRequestsPerMinute);

    public sealed record CreateTenantPlanRequest(
        string Code,
        string Name,
        long? StorageQuotaBytes = null,
        int? UploadsPerMinutePerTenant = null,
        int? UploadsPerMinutePerUser = null,
        int? MaxBranches = null,
        int? MaxActiveStaff = null,
        int? MaxBeds = null,
        bool IsDefault = false,
        string? Reason = null,
        int? ApiRequestsPerMinute = null);

    public sealed record UpdateTenantPlanRequest(
        string Name,
        long? StorageQuotaBytes = null,
        int? UploadsPerMinutePerTenant = null,
        int? UploadsPerMinutePerUser = null,
        int? MaxBranches = null,
        int? MaxActiveStaff = null,
        int? MaxBeds = null,
        bool IsDefault = false,
        string? Reason = null,
        int? ApiRequestsPerMinute = null);

    public sealed record ChangeTenantPlanRequest(Guid PlanId, string Reason = "");

    public sealed record SubscriptionReasonRequest(string Reason = "");

    public sealed record TenantPlanSummary(Guid Id, string Code, string Name);

    public sealed record SubscriptionModuleResponse(
        string Module,
        string State,
        string Access,
        string? BillingPeriod,
        decimal? ListPrice,
        decimal? AgreedPrice,
        DateTimeOffset? PaidThroughUtc,
        DateTimeOffset? GraceEndsAtUtc,
        bool IsLegacyOpenEnded,
        DateTimeOffset? ActivatedAtUtc,
        DateTimeOffset? RemovedAtUtc);

    public sealed record TenantSubscriptionResponse(
        Guid TenantId,
        string TenantName,
        string TenantType,
        TenantPlanSummary Plan,
        string Status,
        bool IsSuspended,
        DateTimeOffset? EarliestPaidThroughUtc,
        int GraceDays,
        string Currency,
        IReadOnlyList<SubscriptionModuleResponse> Modules);

    public sealed record SubscriptionPaymentLineRequest(
        string Module,
        BillingPeriod BillingPeriod,
        int PeriodsCount = 1,
        decimal? DiscountAmount = null,
        decimal? AgreedAmount = null);

    public sealed record RecordSubscriptionPaymentRequest(
        decimal AmountReceived,
        SubscriptionPaymentMethod Method,
        DateTimeOffset ReceivedAtUtc,
        IReadOnlyList<SubscriptionPaymentLineRequest> Lines,
        Guid? Id = null,
        string? Reference = null,
        string? Notes = null,
        string? Reason = null);

    public sealed record SubscriptionPaymentLineResponse(
        string Module,
        string BillingPeriod,
        int PeriodsCount,
        decimal ListAmount,
        decimal DiscountAmount,
        decimal AgreedAmount,
        DateTimeOffset CoversFromUtc,
        DateTimeOffset CoversToUtc);

    // Notes are the platform owner's internal remarks and are left out of the TenantAdmin view.
    public sealed record SubscriptionPaymentResponse(
        Guid Id,
        Guid TenantId,
        decimal AmountReceived,
        string Currency,
        string Method,
        DateTimeOffset ReceivedAtUtc,
        string? Reference,
        string? Notes,
        string Status,
        string? VoidReason,
        DateTimeOffset? VoidedAtUtc,
        DateTimeOffset RecordedAtUtc,
        IReadOnlyList<SubscriptionPaymentLineResponse> Lines);

    public sealed record RecordSubscriptionPaymentResponse(SubscriptionPaymentResponse Payment, TenantSubscriptionResponse Subscription);

    public sealed record RevenueRow(string Key, string Label, decimal Amount, int Count);

    public sealed record RevenueReportResponse(
        DateTimeOffset FromUtc,
        DateTimeOffset ToUtc,
        string GroupBy,
        string Currency,
        decimal Total,
        PagedResult<RevenueRow> Rows);

    public sealed record ExpectedIncomeByModule(string Module, int Tenants, decimal MonthlyAmount);

    public sealed record UnpricedModuleRow(Guid TenantId, string TenantName, string Module);

    // Yearly agreed prices count as one twelfth per month; migrated modules without a price are listed apart.
    public sealed record ExpectedIncomeResponse(
        string Currency,
        decimal MonthlyTotal,
        IReadOnlyList<ExpectedIncomeByModule> ByModule,
        PagedResult<UnpricedModuleRow> WithoutAgreedPrice);

    // DaysLeft is negative for overdue modules (days since the paid period ended).
    public sealed record RenewalRow(
        Guid TenantId,
        string TenantName,
        string Module,
        string State,
        DateTimeOffset? PaidThroughUtc,
        int? DaysLeft,
        decimal? AgreedPrice,
        string? BillingPeriod);
}
