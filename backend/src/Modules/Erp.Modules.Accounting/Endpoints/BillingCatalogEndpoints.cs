using System.Text.Json;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.Modules.Accounting.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Endpoints;

// The tenant's billable services catalog and payers (reference data): read by every staff role of the tenant, changed by
// the TenantAdmin only, every change audited.
public static class BillingCatalogEndpoints
{
    public static IEndpointRouteBuilder MapBillingCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/billing");

        group.MapGet("/services", ListServices)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("ListBillableServices")
            .WithSummary("The tenant's billable services catalog (filter by serviceType, code or name text q, activeOnly).")
            .Produces<PagedResult<BillableServiceResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapPost("/services", CreateService)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("CreateBillableService")
            .WithSummary("Adds a billable service to the catalog (code unique per tenant; doctor and department qualifiers for examinations only).")
            .WithErrorCodes("DUPLICATE_RESOURCE", "DOCTOR_NOT_FOUND")
            .Produces<BillableServiceResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/services/{serviceId:guid}", UpdateService)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("UpdateBillableService")
            .WithSummary("Changes the name, unit, tax category or active flag of a billable service (code, type and qualifiers never change).")
            .WithErrorCodes("BILLABLE_SERVICE_NOT_FOUND")
            .Produces<BillableServiceResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/payers", ListPayers)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("ListPayers")
            .WithSummary("The tenant's payers (insurers, companies, government bodies) prepared for insurance.")
            .Produces<PagedResult<PayerResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapPost("/payers", CreatePayer)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("CreatePayer")
            .WithErrorCodes("DUPLICATE_RESOURCE")
            .Produces<PayerResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPut("/payers/{payerId:guid}", UpdatePayer)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("UpdatePayer")
            .WithErrorCodes("PAYER_NOT_FOUND")
            .Produces<PayerResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> ListServices(
        [AsParameters] OptionalPaging paged,
        string? serviceType,
        string? q,
        bool? activeOnly,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return AccountingAccessGuard.NoTenant(httpContext);

        var query = db.BillableServices.AsNoTracking().Where(s => s.TenantId == tenantId && !s.IsDeleted);
        if (!string.IsNullOrWhiteSpace(serviceType))
            query = query.Where(s => s.ServiceType == serviceType);
        if (activeOnly == true)
            query = query.Where(s => s.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            query = query.Where(s => EF.Functions.ILike(s.Code, pattern) || EF.Functions.ILike(s.Name, pattern));
        }

        var result = await query
            .OrderBy(s => s.ServiceType).ThenBy(s => s.Code)
            .Select(s => new BillableServiceResponse(s.Id, s.ServiceType, s.Code, s.Name, s.NameAr, s.Unit.ToString(), s.DoctorUserId, s.DepartmentId, s.TaxCategory, s.IsActive, s.CreatedAt, s.UpdatedAt))
            .ToPagedResultAsync(paged, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateService(
        CreateBillableServiceRequest request,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IUserLookupService userLookup,
        IAuditLogService audit,
        PriceCache priceCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);

        if (request.Id is { } clientId && await db.BillableServices.AnyAsync(s => s.Id == clientId, ct))
            return Duplicate(httpContext, "A billable service with this id already exists.");

        var code = BillableService.NormalizeCode(request.Code);
        if (await db.BillableServices.AnyAsync(s => s.TenantId == tenantId && s.Code == code, ct))
            return Duplicate(httpContext, "A billable service with this code already exists in the catalog.");

        if (request.DoctorUserId is { } doctorId)
        {
            var doctor = await userLookup.GetUserAccountAsync(doctorId, ct);
            if (doctor is null || !doctor.IsActive || doctor.TenantId != tenantId || !string.Equals(doctor.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase))
                return AccountingAccessGuard.NotFound(httpContext, "Doctor could not be found in this tenant.", "DOCTOR_NOT_FOUND");
        }

        var service = BillableService.Create(request.Id, tenantId, request.ServiceType, code, request.Name, request.NameAr, request.Unit,
            request.DoctorUserId, request.DepartmentId, request.TaxCategory, userId);
        db.BillableServices.Add(service);
        await db.SaveChangesAsync(ct);
        priceCache.Evict(tenantId);

        await audit.LogAsync(userId, tenantId, ModuleNames.Accounting, nameof(BillableService), service.Id.ToString(), "CreateBillableService",
            null, JsonSerializer.Serialize(new { service.ServiceType, service.Code, service.Name, Unit = service.Unit.ToString(), service.DoctorUserId, service.DepartmentId }), null, ct);

        return Results.Created($"/api/billing/services/{service.Id}", Map(service));
    }

    private static async Task<IResult> UpdateService(
        Guid serviceId,
        UpdateBillableServiceRequest request,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IAuditLogService audit,
        PriceCache priceCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);

        var service = await db.BillableServices.FirstOrDefaultAsync(s => s.Id == serviceId && s.TenantId == tenantId && !s.IsDeleted, ct);
        if (service is null)
            return AccountingAccessGuard.NotFound(httpContext, "Billable service could not be found.", "BILLABLE_SERVICE_NOT_FOUND");

        var before = new { service.Name, service.NameAr, Unit = service.Unit.ToString(), service.TaxCategory, service.IsActive };
        service.Update(request.Name, request.NameAr, request.Unit, request.TaxCategory, request.IsActive, userId, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        priceCache.Evict(tenantId);

        await audit.LogAsync(userId, tenantId, ModuleNames.Accounting, nameof(BillableService), service.Id.ToString(), "UpdateBillableService",
            JsonSerializer.Serialize(before),
            JsonSerializer.Serialize(new { service.Name, service.NameAr, Unit = service.Unit.ToString(), service.TaxCategory, service.IsActive }), null, ct);

        return Results.Ok(Map(service));
    }

    private static async Task<IResult> ListPayers(
        [AsParameters] OptionalPaging paged,
        bool? activeOnly,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return AccountingAccessGuard.NoTenant(httpContext);

        var query = db.Payers.AsNoTracking().Where(p => p.TenantId == tenantId && !p.IsDeleted);
        if (activeOnly == true)
            query = query.Where(p => p.IsActive);

        var result = await query
            .OrderBy(p => p.Name)
            .Select(p => new PayerResponse(p.Id, p.Name, p.PayerType.ToString(), p.IsActive, p.CreatedAt, p.UpdatedAt))
            .ToPagedResultAsync(paged, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreatePayer(
        CreatePayerRequest request,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IAuditLogService audit,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);

        if (request.Id is { } clientId && await db.Payers.AnyAsync(p => p.Id == clientId, ct))
            return Duplicate(httpContext, "A payer with this id already exists.");

        var payer = Payer.Create(request.Id, tenantId, request.Name, request.PayerType, userId);
        db.Payers.Add(payer);
        await db.SaveChangesAsync(ct);

        await audit.LogAsync(userId, tenantId, ModuleNames.Accounting, nameof(Payer), payer.Id.ToString(), "CreatePayer",
            null, JsonSerializer.Serialize(new { payer.Name, PayerType = payer.PayerType.ToString() }), null, ct);

        return Results.Created($"/api/billing/payers/{payer.Id}", MapPayer(payer));
    }

    private static async Task<IResult> UpdatePayer(
        Guid payerId,
        UpdatePayerRequest request,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IAuditLogService audit,
        PriceCache priceCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return AccountingAccessGuard.NoTenant(httpContext);

        var payer = await db.Payers.FirstOrDefaultAsync(p => p.Id == payerId && p.TenantId == tenantId && !p.IsDeleted, ct);
        if (payer is null)
            return AccountingAccessGuard.NotFound(httpContext, "Payer could not be found.", "PAYER_NOT_FOUND");

        var before = new { payer.Name, PayerType = payer.PayerType.ToString(), payer.IsActive };
        payer.Update(request.Name, request.PayerType, request.IsActive, userId, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        priceCache.Evict(tenantId);

        await audit.LogAsync(userId, tenantId, ModuleNames.Accounting, nameof(Payer), payer.Id.ToString(), "UpdatePayer",
            JsonSerializer.Serialize(before), JsonSerializer.Serialize(new { payer.Name, PayerType = payer.PayerType.ToString(), payer.IsActive }), null, ct);

        return Results.Ok(MapPayer(payer));
    }

    internal static BillableServiceResponse Map(BillableService s)
        => new(s.Id, s.ServiceType, s.Code, s.Name, s.NameAr, s.Unit.ToString(), s.DoctorUserId, s.DepartmentId, s.TaxCategory, s.IsActive, s.CreatedAt, s.UpdatedAt);

    private static PayerResponse MapPayer(Payer p) => new(p.Id, p.Name, p.PayerType.ToString(), p.IsActive, p.CreatedAt, p.UpdatedAt);

    internal static IResult Duplicate(HttpContext httpContext, string message)
        => Results.Conflict(ErrorResponse.Conflict(message, code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));
}
