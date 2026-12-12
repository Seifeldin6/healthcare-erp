using System.Text.Json;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.Modules.Accounting.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Endpoints;

// Self-pay and payer price lists of a tenant (optionally one branch). Prices are history rows; every change is audited
// ChangePrice with the old and new price, and never alters a charge item already published.
public static class PriceListEndpoints
{
    public static IEndpointRouteBuilder MapPriceListEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/billing");

        group.MapGet("/price-lists", ListPriceLists)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("ListPriceLists")
            .WithSummary("The tenant's price lists (filter by kind, payerId, branchId, status).")
            .Produces<PagedResult<PriceListResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/price-lists/{priceListId:guid}", GetPriceList)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("GetPriceList")
            .WithSummary("A price list with the prices valid now, or at the instant given by at.")
            .WithErrorCodes("PRICE_LIST_NOT_FOUND")
            .Produces<PriceListDetailResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/price-lists", CreatePriceList)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("CreatePriceList")
            .WithSummary("Creates a self-pay or payer price list for the tenant or one branch; isDefault makes it the default of its scope.")
            .WithErrorCodes("DUPLICATE_RESOURCE", "PAYER_NOT_FOUND", "BRANCH_NOT_FOUND")
            .Produces<PriceListResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/price-lists/{priceListId:guid}/make-default", MakeDefault)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("MakeDefaultPriceList")
            .WithSummary("Makes the list the default of its scope (the previous default stays as a non-default list).")
            .WithErrorCodes("PRICE_LIST_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<PriceListResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/price-lists/{priceListId:guid}/items/{serviceId:guid}", SetPrice)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("SetPriceListItemPrice")
            .WithSummary("Sets the price of a service in the list from now: closes the current row and opens the next one (audited ChangePrice).")
            .WithErrorCodes("PRICE_LIST_NOT_FOUND", "BILLABLE_SERVICE_NOT_FOUND", "INVALID_STATUS_TRANSITION", "INVALID_AMOUNT", "CONCURRENCY_CONFLICT", "DUPLICATE_RESOURCE")
            .Produces<PriceListItemResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/price-lists/{priceListId:guid}/archive", Archive)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("ArchivePriceList")
            .WithSummary("Archives a list (reason required). The default list of a scope cannot be archived.")
            .WithErrorCodes("PRICE_LIST_NOT_FOUND", "PRICE_LIST_IN_USE", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<PriceListResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/price-lists/{priceListId:guid}/history", GetHistory)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("GetPriceHistory")
            .WithSummary("Every price a service ever had in the list, newest first.")
            .WithErrorCodes("PRICE_LIST_NOT_FOUND", "BILLABLE_SERVICE_NOT_FOUND")
            .Produces<IReadOnlyList<PriceListItemResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/price-quote", Quote)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("GetPriceQuote")
            .WithSummary("The price the system would charge now for a service type (and code, branch, doctor, department, payer).")
            .WithErrorCodes("PRICE_NOT_SET", "PAYER_NOT_FOUND", "VALIDATION_ERROR")
            .Produces<PriceQuote>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> ListPriceLists(
        [AsParameters] OptionalPaging paged,
        PriceListKind? kind,
        Guid? payerId,
        Guid? branchId,
        PriceListStatus? status,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return AccountingAccessGuard.NoTenant(httpContext);

        var query = db.PriceLists.AsNoTracking().Where(l => l.TenantId == tenantId && !l.IsDeleted);
        if (kind.HasValue)
            query = query.Where(l => l.Kind == kind.Value);
        if (payerId.HasValue)
            query = query.Where(l => l.PayerId == payerId.Value);
        if (branchId.HasValue)
            query = query.Where(l => l.BranchId == branchId.Value);
        if (status.HasValue)
            query = query.Where(l => l.Status == status.Value);

        var result = await query
            .OrderByDescending(l => l.IsDefault).ThenBy(l => l.Name)
            .Select(l => new PriceListResponse(l.Id, l.Name, l.Kind.ToString(), l.PayerId, l.BranchId, l.Currency, l.IsDefault, l.Status.ToString(), l.ArchivedAtUtc, l.CreatedAt, l.UpdatedAt))
            .ToPagedResultAsync(paged, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetPriceList(
        Guid priceListId,
        DateTimeOffset? at,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return AccountingAccessGuard.NoTenant(httpContext);

        var list = await db.PriceLists.AsNoTracking().FirstOrDefaultAsync(l => l.Id == priceListId && l.TenantId == tenantId && !l.IsDeleted, ct);
        if (list is null)
            return ListNotFound(httpContext);

        var instant = (at ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var items = await ItemRowsAsync(db, db.PriceListItems.AsNoTracking()
            .Where(i => i.PriceListId == list.Id && i.ValidFromUtc <= instant && (i.ValidToUtc == null || i.ValidToUtc > instant)), newestFirst: false, ct);
        return Results.Ok(new PriceListDetailResponse(Map(list), instant, items));
    }

    private static async Task<IResult> CreatePriceList(
        CreatePriceListRequest request,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IBranchDirectory branches,
        PaymentOptions paymentOptions,
        IAuditLogService audit,
        PriceCache priceCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);

        if (request.Id is { } clientId && await db.PriceLists.AnyAsync(l => l.Id == clientId, ct))
            return BillingCatalogEndpoints.Duplicate(httpContext, "A price list with this id already exists.");

        if (request.BranchId is { } branchId)
        {
            var branch = await branches.GetBranchAsync(branchId, ct);
            if (branch is null || !branch.IsActive || branch.TenantId != tenantId)
                return AccountingAccessGuard.NotFound(httpContext, "Branch could not be found in this tenant.", "BRANCH_NOT_FOUND");
        }

        if (request.Kind == PriceListKind.Payer &&
            !await db.Payers.AnyAsync(p => p.Id == request.PayerId && p.TenantId == tenantId && p.IsActive && !p.IsDeleted, ct))
        {
            return AccountingAccessGuard.NotFound(httpContext, "Payer could not be found in this tenant.", "PAYER_NOT_FOUND");
        }

        var now = DateTimeOffset.UtcNow;
        var list = PriceList.Create(request.Id, tenantId, request.Name, request.Kind, request.PayerId, request.BranchId, paymentOptions.Currency, request.IsDefault, userId);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        Guid? previousDefaultId = null;
        if (request.IsDefault)
        {
            await AccountingLocks.LockTenantPriceListsAsync(db, tenantId, ct);
            previousDefaultId = await ClearDefaultOfScopeAsync(db, list, userId, now, ct);
        }

        db.PriceLists.Add(list);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        priceCache.Evict(tenantId);

        await audit.LogAsync(userId, tenantId, ModuleNames.Accounting, nameof(PriceList), list.Id.ToString(), "CreatePriceList",
            null, JsonSerializer.Serialize(new { list.Name, Kind = list.Kind.ToString(), list.PayerId, list.BranchId, list.Currency, list.IsDefault, PreviousDefaultId = previousDefaultId }), null, ct);

        return Results.Created($"/api/billing/price-lists/{list.Id}", Map(list));
    }

    private static async Task<IResult> MakeDefault(
        Guid priceListId,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IAuditLogService audit,
        PriceCache priceCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AccountingLocks.LockTenantPriceListsAsync(db, tenantId, ct);

        var list = await db.PriceLists.FirstOrDefaultAsync(l => l.Id == priceListId && l.TenantId == tenantId && !l.IsDeleted, ct);
        if (list is null)
            return ListNotFound(httpContext);
        if (list.IsDefault)
            return Results.Ok(Map(list));

        var now = DateTimeOffset.UtcNow;
        var previousDefaultId = await ClearDefaultOfScopeAsync(db, list, userId, now, ct);
        list.MakeDefault(userId, now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        priceCache.Evict(tenantId);

        await audit.LogAsync(userId, tenantId, ModuleNames.Accounting, nameof(PriceList), list.Id.ToString(), "MakeDefaultPriceList",
            JsonSerializer.Serialize(new { PreviousDefaultId = previousDefaultId }), JsonSerializer.Serialize(new { DefaultId = list.Id }), null, ct);

        return Results.Ok(Map(list));
    }

    private static async Task<IResult> SetPrice(
        Guid priceListId,
        Guid serviceId,
        SetPriceRequest request,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IAuditLogService audit,
        PriceCache priceCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);

        var list = await db.PriceLists.FirstOrDefaultAsync(l => l.Id == priceListId && l.TenantId == tenantId && !l.IsDeleted, ct);
        if (list is null)
            return ListNotFound(httpContext);

        var service = await db.BillableServices.FirstOrDefaultAsync(s => s.Id == serviceId && s.TenantId == tenantId && !s.IsDeleted, ct);
        if (service is null)
            return AccountingAccessGuard.NotFound(httpContext, "Billable service could not be found.", "BILLABLE_SERVICE_NOT_FOUND");

        var current = await db.PriceListItems.FirstOrDefaultAsync(i => i.PriceListId == list.Id && i.BillableServiceId == service.Id && i.ValidToUtc == null, ct);
        var previousPrice = current?.UnitPrice;
        var next = list.SetPrice(current, service, request.UnitPrice, userId, request.Reason, DateTimeOffset.UtcNow);
        if (next is null)
            return Results.Ok(ToItem(current!, service));

        db.PriceListItems.Add(next);
        await db.SaveChangesAsync(ct);
        priceCache.Evict(tenantId);

        await audit.LogAsync(userId, tenantId, ModuleNames.Accounting, nameof(PriceListItem), next.Id.ToString(), "ChangePrice",
            JsonSerializer.Serialize(new { PriceListId = list.Id, ServiceId = service.Id, service.Code, UnitPrice = previousPrice, PreviousItemId = current?.Id }),
            JsonSerializer.Serialize(new { PriceListId = list.Id, ServiceId = service.Id, service.Code, next.UnitPrice, list.Currency, next.ValidFromUtc }),
            next.ChangeReason, ct);

        return Results.Ok(ToItem(next, service));
    }

    private static async Task<IResult> Archive(
        Guid priceListId,
        ArchivePriceListRequest request,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IAuditLogService audit,
        PriceCache priceCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);

        var list = await db.PriceLists.FirstOrDefaultAsync(l => l.Id == priceListId && l.TenantId == tenantId && !l.IsDeleted, ct);
        if (list is null)
            return ListNotFound(httpContext);

        list.Archive(userId, request.Reason, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        priceCache.Evict(tenantId);

        await audit.LogAsync(userId, tenantId, ModuleNames.Accounting, nameof(PriceList), list.Id.ToString(), "ArchivePriceList",
            JsonSerializer.Serialize(new { Status = PriceListStatus.Active.ToString() }), JsonSerializer.Serialize(new { Status = list.Status.ToString() }), list.ArchiveReason, ct);

        return Results.Ok(Map(list));
    }

    private static async Task<IResult> GetHistory(
        Guid priceListId,
        Guid serviceId,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return AccountingAccessGuard.NoTenant(httpContext);

        if (!await db.PriceLists.AnyAsync(l => l.Id == priceListId && l.TenantId == tenantId && !l.IsDeleted, ct))
            return ListNotFound(httpContext);
        if (!await db.BillableServices.AnyAsync(s => s.Id == serviceId && s.TenantId == tenantId && !s.IsDeleted, ct))
            return AccountingAccessGuard.NotFound(httpContext, "Billable service could not be found.", "BILLABLE_SERVICE_NOT_FOUND");

        var rows = await ItemRowsAsync(db, db.PriceListItems.AsNoTracking().Where(i => i.PriceListId == priceListId && i.BillableServiceId == serviceId), newestFirst: true, ct);
        return Results.Ok(rows);
    }

    private static async Task<IResult> Quote(
        string? serviceType,
        string? code,
        Guid? branchId,
        Guid? doctorUserId,
        Guid? departmentId,
        Guid? payerId,
        AccountingAccessGuard guard,
        IPriceListReader reader,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return AccountingAccessGuard.NoTenant(httpContext);

        if (string.IsNullOrWhiteSpace(serviceType) || !ChargeableServiceTypes.All.Contains(serviceType))
            return Results.BadRequest(ErrorResponse.BadRequest($"serviceType must be one of: {string.Join(", ", ChargeableServiceTypes.All)}.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        if (payerId is { } payer && !await reader.PayerExistsAsync(tenantId, payer, ct))
            return AccountingAccessGuard.NotFound(httpContext, "Payer could not be found in this tenant.", "PAYER_NOT_FOUND");

        var quote = await reader.GetPriceAsync(new PriceQuery(tenantId, branchId, serviceType, code, doctorUserId, departmentId, payerId), ct);
        return quote is null
            ? AccountingAccessGuard.NotFound(httpContext, "No price applies to this service.", "PRICE_NOT_SET")
            : Results.Ok(quote);
    }

    // The previous default of the same scope loses its flag in the same transaction (the caller holds the tenant lock).
    private static async Task<Guid?> ClearDefaultOfScopeAsync(AccountingDbContext db, PriceList list, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var previous = await db.PriceLists
            .Where(l => l.TenantId == list.TenantId && l.Id != list.Id && l.IsDefault && l.Status == PriceListStatus.Active && !l.IsDeleted &&
                        l.Kind == list.Kind && l.PayerId == list.PayerId && l.BranchId == list.BranchId)
            .ToListAsync(ct);
        foreach (var old in previous)
            old.ClearDefault(userId, now);
        // Saved before the new default is written, so the one-default-per-scope index never sees two defaults at once.
        if (previous.Count > 0)
            await db.SaveChangesAsync(ct);
        return previous.FirstOrDefault()?.Id;
    }

    private static async Task<List<PriceListItemResponse>> ItemRowsAsync(AccountingDbContext db, IQueryable<PriceListItem> items, bool newestFirst, CancellationToken ct)
    {
        var joined = items.Join(db.BillableServices.AsNoTracking(), i => i.BillableServiceId, s => s.Id, (i, s) => new { Item = i, Service = s });
        var ordered = newestFirst
            ? joined.OrderByDescending(x => x.Item.ValidFromUtc)
            : joined.OrderBy(x => x.Service.ServiceType).ThenBy(x => x.Service.Code);
        return await ordered
            .Select(x => new PriceListItemResponse(
                x.Item.Id, x.Item.PriceListId, x.Item.BillableServiceId, x.Service.ServiceType, x.Service.Code, x.Service.Name, x.Service.Unit.ToString(),
                x.Item.UnitPrice, x.Item.ValidFromUtc, x.Item.ValidToUtc, x.Item.ChangedByUserId, x.Item.ChangeReason))
            .ToListAsync(ct);
    }

    private static PriceListItemResponse ToItem(PriceListItem i, BillableService s)
        => new(i.Id, i.PriceListId, i.BillableServiceId, s.ServiceType, s.Code, s.Name, s.Unit.ToString(), i.UnitPrice, i.ValidFromUtc, i.ValidToUtc, i.ChangedByUserId, i.ChangeReason);

    internal static PriceListResponse Map(PriceList l)
        => new(l.Id, l.Name, l.Kind.ToString(), l.PayerId, l.BranchId, l.Currency, l.IsDefault, l.Status.ToString(), l.ArchivedAtUtc, l.CreatedAt, l.UpdatedAt);

    private static IResult ListNotFound(HttpContext httpContext)
        => AccountingAccessGuard.NotFound(httpContext, "Price list could not be found.", "PRICE_LIST_NOT_FOUND");
}
