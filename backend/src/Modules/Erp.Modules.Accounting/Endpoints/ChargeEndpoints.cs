using System.Text.Json;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.Modules.Accounting.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Endpoints;

// Running bill and charge lists built from the charge items store. The front desk and the TenantAdmin see their tenant's
// items with procedure and medicine lines as unnamed subtotals (owner decision, task 16); the patient sees the own
// outpatient bills in the app (a guardian a dependent's), never an inpatient bill (rules.md PATIENT APP). SuperAdmin never.
public static class ChargeEndpoints
{
    public static IEndpointRouteBuilder MapChargeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/billing");

        group.MapGet("/running-bills/{encounterType}/{encounterId:guid}", GetRunningBill)
            .RequireAuthorization(Policies.BillingDeskRead)
            .WithName("GetRunningBill")
            .WithSummary("Running bill of one encounter (Outpatient: the booking id; Inpatient: the admission id): lines by service type, totals, deposits, refunds and the balance.")
            .WithErrorCodes("ENCOUNTER_NOT_FOUND")
            .Produces<RunningBillResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/me/running-bills/{encounterType}/{encounterId:guid}", GetMyRunningBill)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("GetMyRunningBill")
            .WithSummary("The signed-in patient's own outpatient bill (or a dependent's, with dependentPatientId); inpatient bills are not shown in the app.")
            .WithErrorCodes("ENCOUNTER_NOT_FOUND", "DEPENDENT_NOT_LINKED", "INVALID_PATIENT_IDENTITY")
            .Produces<RunningBillResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/patients/{patientId:guid}/charges", GetPatientCharges)
            .RequireAuthorization(Policies.BillingDeskRead)
            .WithName("GetPatientCharges")
            .WithSummary("A patient's charge items at the caller's tenant, newest first (filters from, to, encounterType, status).")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<PagedResult<ChargeLineResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        return app;
    }

    private static async Task<IResult> GetRunningBill(
        string encounterType,
        Guid encounterId,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || !guard.IsDesk)
            return AccountingAccessGuard.NoTenant(httpContext);

        if (Encounter(encounterType) is not { } type)
            return EncounterNotFound(httpContext);

        var items = await db.ChargeItems.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.EncounterType == type && c.EncounterId == encounterId)
            .ToListAsync(ct);
        var entries = await db.PatientAccountEntries.AsNoTracking()
            .Where(e => e.TenantId == tenantId && e.EncounterType == type && e.EncounterId == encounterId)
            .Select(e => new { e.EntryType, e.Amount, e.PatientId, e.Currency })
            .ToListAsync(ct);
        // An admission with a deposit but no charge yet (before its first census) still has a bill.
        if (items.Count == 0 && entries.Count == 0)
            return EncounterNotFound(httpContext);

        return Results.Ok(BuildBill(type, encounterId, items, entries.Where(e => e.EntryType == AccountEntryType.Deposit).Sum(e => e.Amount),
            entries.Where(e => e.EntryType == AccountEntryType.DepositRefund).Sum(e => e.Amount), hideClinicalNames: true,
            items.Count == 0 ? entries[0].PatientId : null, items.Count == 0 ? entries[0].Currency : null));
    }

    private static async Task<IResult> GetMyRunningBill(
        string encounterType,
        Guid encounterId,
        Guid? dependentPatientId,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        IPatientGuardianshipReader guardianship,
        IAuditLogService audit,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.PatientId is not { } ownPatientId)
            return Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));

        var patientId = ownPatientId;
        if (dependentPatientId is { } dependentId && dependentId != ownPatientId)
        {
            if (!await guardianship.IsGuardianOfAsync(ownPatientId, dependentId, ct))
            {
                return Results.Json(
                    ErrorResponse.Forbidden("You are not the verified guardian of this family member.", code: "DEPENDENT_NOT_LINKED", traceId: httpContext.TraceIdentifier),
                    statusCode: StatusCodes.Status403Forbidden);
            }

            patientId = dependentId;
        }

        // The app never shows an inpatient bill (rules.md PATIENT APP).
        if (Encounter(encounterType) is not EncounterTypes.Outpatient)
            return EncounterNotFound(httpContext);

        var items = await db.ChargeItems.AsNoTracking()
            .Where(c => c.PatientId == patientId && c.EncounterType == EncounterTypes.Outpatient && c.EncounterId == encounterId)
            .ToListAsync(ct);
        if (items.Count == 0)
            return EncounterNotFound(httpContext);

        if (patientId != ownPatientId)
        {
            await audit.LogAsync(guard.UserId, items[0].TenantId, ModuleNames.Accounting, "RunningBill", encounterId.ToString(), "ReadDependentRecord",
                null, JsonSerializer.Serialize(new { DependentPatientId = patientId, Read = "RunningBill" }), null, ct);
        }

        return Results.Ok(BuildBill(EncounterTypes.Outpatient, encounterId, items, 0m, 0m, hideClinicalNames: false));
    }

    private static async Task<IResult> GetPatientCharges(
        Guid patientId,
        [AsParameters] OptionalPaging paged,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? encounterType,
        ChargeItemStatus? status,
        AccountingAccessGuard guard,
        AccountingDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || !guard.IsDesk)
            return AccountingAccessGuard.NoTenant(httpContext);

        if (from is { } f && to is { } t && f > t)
            return Results.BadRequest(ErrorResponse.BadRequest("from must not be after to.", code: "INVALID_DATE_RANGE", traceId: httpContext.TraceIdentifier));

        var query = db.ChargeItems.AsNoTracking().Where(c => c.TenantId == tenantId && c.PatientId == patientId);
        if (from.HasValue)
            query = query.Where(c => c.RenderedAtUtc >= from.Value.ToUniversalTime());
        if (to.HasValue)
            query = query.Where(c => c.RenderedAtUtc <= to.Value.ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(encounterType))
            query = query.Where(c => c.EncounterType == encounterType);
        if (status.HasValue)
            query = query.Where(c => c.Status == status.Value);

        var page = await query.OrderByDescending(c => c.RenderedAtUtc).ThenBy(c => c.Id).ToPagedResultAsync(paged, ct);
        var lines = page.Items.Select(c => Line(c, hideClinicalNames: true)).ToList();
        return Results.Ok(PagedResult<ChargeLineResponse>.Create(lines, page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static RunningBillResponse BuildBill(
        string encounterType, Guid encounterId, IReadOnlyList<ChargeItem> items, decimal deposits, decimal depositRefunds, bool hideClinicalNames,
        Guid? patientIdWithoutItems = null, string? currencyWithoutItems = null)
    {
        var active = items.Where(c => c.Status == ChargeItemStatus.Active).ToList();
        var groups = items
            .GroupBy(c => c.ServiceType)
            .OrderBy(g => ChargeableServiceTypes.All.Contains(g.Key) ? ChargeableServiceTypes.All.ToList().IndexOf(g.Key) : int.MaxValue)
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var groupActive = g.Where(c => c.Status == ChargeItemStatus.Active).ToList();
                var itemized = !(hideClinicalNames && ChargeableServiceTypes.IsClinicallyNamed(g.Key));
                return new RunningBillGroup(
                    g.Key,
                    itemized,
                    groupActive.Count,
                    groupActive.Sum(c => c.Quantity),
                    groupActive.Sum(c => c.Amount),
                    itemized ? g.OrderBy(c => c.RenderedAtUtc).Select(c => Line(c, hideClinicalNames)).ToList() : null);
            })
            .ToList();

        var onAccount = active.Where(c => c.SettlementStatus == ChargeSettlementStatuses.OnAccount).Sum(c => c.Amount);
        return new RunningBillResponse(
            encounterType,
            encounterId,
            items.Count > 0 ? items[0].PatientId : patientIdWithoutItems!.Value,
            items.Count > 0 ? items[0].Currency : currencyWithoutItems!,
            groups,
            active.Sum(c => c.Amount),
            active.Where(c => c.SettlementStatus == ChargeSettlementStatuses.PaidAtPointOfService).Sum(c => c.Amount),
            onAccount,
            deposits,
            depositRefunds,
            onAccount - deposits + depositRefunds,
            active.Count(c => c.PriceSource == ChargePriceSources.Unpriced),
            items.Count(c => c.Status == ChargeItemStatus.Voided));
    }

    private static ChargeLineResponse Line(ChargeItem c, bool hideClinicalNames)
    {
        var hideName = hideClinicalNames && ChargeableServiceTypes.IsClinicallyNamed(c.ServiceType);
        return new ChargeLineResponse(
            c.Id, c.EncounterType, c.EncounterId, c.BranchId, c.ServiceType,
            hideName ? null : c.ServiceCode,
            hideName ? null : c.Description,
            c.Quantity, c.UnitPrice, c.ListUnitPrice, c.Amount, c.Currency, c.PriceSource, c.PaymentMethod, c.SettlementStatus,
            c.Status.ToString(), c.RenderedAtUtc, c.VoidReasonCode, c.VoidedAtUtc);
    }

    private static string? Encounter(string encounterType)
        => EncounterTypes.All.FirstOrDefault(t => string.Equals(t, encounterType, StringComparison.OrdinalIgnoreCase));

    private static IResult EncounterNotFound(HttpContext httpContext)
        => AccountingAccessGuard.NotFound(httpContext, "No charges exist for this encounter.", "ENCOUNTER_NOT_FOUND");
}
