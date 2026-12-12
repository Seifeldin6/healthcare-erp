using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Responses;
using Erp.SharedKernel.Sync;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Endpoints;

// Change feeds of the tenant's catalog and prices, so an offline desk can price a walk-in from its local copy. Price rows
// are history: a closed row arrives again with its ValidToUtc, and the device picks the row valid at the visit time.
public static class AccountingSyncEndpoints
{
    public const string ServicesCollection = "billable-services";
    public const string PriceListsCollection = "price-lists";
    public const string PriceListItemsCollection = "price-list-items";

    public static IEndpointRouteBuilder MapAccountingSyncEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/billing/sync");

        group.MapGet("/billable-services", GetServiceChanges)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("SyncBillableServices")
            .WithSummary("Changes to the tenant's billable services catalog since the cursor.")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .Produces<SyncFeedResponse<BillableServiceSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/price-lists", GetPriceListChanges)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("SyncPriceLists")
            .WithSummary("Changes to the tenant's price lists (default flag, status) since the cursor.")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .Produces<SyncFeedResponse<PriceListSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/price-list-items", GetPriceListItemChanges)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("SyncPriceListItems")
            .WithSummary("Changes to the tenant's price rows (new prices and closed ones) since the cursor.")
            .WithErrorCodes("SYNC_CURSOR_INVALID")
            .Produces<SyncFeedResponse<PriceListItemSyncDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        return app;
    }

    private static async Task<IResult> GetServiceChanges(
        [AsParameters] SyncFeedRequest feed,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);
        if (!TryCursor(feed, ServicesCollection, userId, httpContext, out var cursor, out var error))
            return error;

        var query = db.BillableServices.IgnoreQueryFilters().Where(s => s.TenantId == tenantId);
        return Results.Ok(await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, s => new BillableServiceSyncDto(
            s.ServiceType, s.Code, s.Name, s.NameAr, s.Unit.ToString(), s.DoctorUserId, s.DepartmentId, s.IsActive), ct));
    }

    private static async Task<IResult> GetPriceListChanges(
        [AsParameters] SyncFeedRequest feed,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);
        if (!TryCursor(feed, PriceListsCollection, userId, httpContext, out var cursor, out var error))
            return error;

        var query = db.PriceLists.IgnoreQueryFilters().Where(l => l.TenantId == tenantId);
        return Results.Ok(await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, l => new PriceListSyncDto(
            l.Name, l.Kind.ToString(), l.PayerId, l.BranchId, l.Currency, l.IsDefault, l.Status.ToString()), ct));
    }

    private static async Task<IResult> GetPriceListItemChanges(
        [AsParameters] SyncFeedRequest feed,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);
        if (!TryCursor(feed, PriceListItemsCollection, userId, httpContext, out var cursor, out var error))
            return error;

        var query = db.PriceListItems.IgnoreQueryFilters().Where(i => i.TenantId == tenantId);
        return Results.Ok(await SyncFeedReader.ReadAsync(db, query, cursor, feed.EffectiveLimit, i => new PriceListItemSyncDto(
            i.PriceListId, i.BillableServiceId, i.UnitPrice, i.ValidFromUtc, i.ValidToUtc), ct));
    }

    private static bool TryCursor(SyncFeedRequest feed, string collection, Guid userId, HttpContext httpContext, out SyncCursor cursor, out IResult error)
    {
        error = Results.Empty;
        if (SyncCursor.TryDecode(feed.Cursor, collection, $"{userId:N}:tenant", out cursor))
            return true;

        error = Results.BadRequest(ErrorResponse.BadRequest(
            "The sync cursor is not valid for this feed. Start again without a cursor.",
            code: "SYNC_CURSOR_INVALID",
            traceId: httpContext.TraceIdentifier));
        return false;
    }
}
