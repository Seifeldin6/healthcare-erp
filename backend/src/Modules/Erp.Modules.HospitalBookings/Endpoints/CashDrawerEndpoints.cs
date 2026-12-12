using System.Globalization;
using System.Text.Json;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Services;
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

namespace Erp.Modules.HospitalBookings.Endpoints;

// Reception cash drawer per shift. A cashier opens a drawer at a branch (offline too, with a client id); desk payments
// and desk refunds the cashier records while it is open are attached to it by the server; closing compares the counted
// cash with the expected cash computed on the server and records the variance (audited, a note is required for any
// difference). Reception sees and closes only its own shifts; the TenantAdmin every shift of the tenant; SuperAdmin reads.
public static class CashDrawerEndpoints
{
    public static IEndpointRouteBuilder MapCashDrawerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hospital-bookings/cash-drawer/shifts");

        group.MapPost("/", OpenShift)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .WithName("OpenCashDrawerShift")
            .WithSummary("Opens the caller's cash drawer at a branch with the counted opening balance. Accepts a client-generated id (offline).")
            .WithErrorCodes("HOSPITAL_NOT_FOUND", "CASH_DRAWER_SHIFT_ALREADY_OPEN", "DUPLICATE_RESOURCE", "INVALID_AMOUNT")
            .Produces<CashDrawerShiftReport>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/current", GetCurrentShift)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .WithName("GetCurrentCashDrawerShift")
            .WithErrorCodes("CASH_DRAWER_SHIFT_NOT_FOUND")
            .Produces<CashDrawerShiftReport>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{shiftId:guid}/close", CloseShift)
            .RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .AllowWhenModuleReadOnly()
            .WithName("CloseCashDrawerShift")
            .WithSummary("Closes the shift with the counted cash. Expected cash = opening balance + cash collected - cash refunded, computed on the server; the variance is recorded and audited.")
            .WithErrorCodes("CASH_DRAWER_SHIFT_NOT_FOUND", "CASH_DRAWER_SHIFT_CLOSED", "CONCURRENCY_CONFLICT", "INVALID_AMOUNT")
            .Produces<CashDrawerShiftReport>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/", ListShifts)
            .RequireAuthorization(Policies.CashDrawerRead)
            .WithName("ListCashDrawerShifts")
            .Produces<PagedResult<CashDrawerShiftResponse>>(StatusCodes.Status200OK);

        group.MapGet("/{shiftId:guid}", GetShiftReport)
            .RequireAuthorization(Policies.CashDrawerRead)
            .WithName("GetCashDrawerShiftReport")
            .WithSummary("The shift's closing (or running) report: collections and desk refunds by payment method, expected and counted cash, variance, and a printable document.")
            .WithErrorCodes("CASH_DRAWER_SHIFT_NOT_FOUND")
            .Produces<CashDrawerShiftReport>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/{shiftId:guid}/report.pdf", GetShiftReportPdf)
            .RequireAuthorization(Policies.CashDrawerRead)
            .WithName("GetCashDrawerShiftReportPdf")
            .WithErrorCodes("CASH_DRAWER_SHIFT_NOT_FOUND")
            .Produces<byte[]>(StatusCodes.Status200OK, "application/pdf");

        return app;
    }

    private static async Task<IResult> OpenShift(
        OpenCashDrawerShiftRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IEnumerable<ICashDrawerCollectionSource> sources,
        PaymentOptions payments,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var center = await db.HospitalCenters.AsNoTracking().FirstOrDefaultAsync(h => h.Id == request.HospitalCenterId && !h.IsDeleted, ct);
        if (center is null || !guard.OwnsCenter(center) || currentUser.UserId is not { } userId)
            return HospitalAccessGuard.NotFound(httpContext, "Hospital center could not be found.", "HOSPITAL_NOT_FOUND");

        if (request.Id is { } clientId && await db.CashDrawerShifts.IgnoreQueryFilters().AnyAsync(s => s.Id == clientId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A cash drawer shift with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        if (await FrontDeskSequences.OpenShiftIdAsync(db, userId, center.Id, ct) is not null)
            return ShiftAlreadyOpen(httpContext);

        var shift = CashDrawerShift.Open(request.Id, center.TenantId, center.Id, userId, request.OpeningBalance, payments.Currency, request.OpenedOnDeviceAtUtc, DateTimeOffset.UtcNow);
        db.CashDrawerShifts.Add(shift);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The partial unique index (one open drawer per cashier and branch) caught a concurrent open.
            return ShiftAlreadyOpen(httpContext);
        }

        await auditLogService.LogAsync(
            userId, center.TenantId, ModuleNames.HospitalBookings, nameof(CashDrawerShift), shift.Id.ToString(), "OpenCashDrawerShift", null,
            JsonSerializer.Serialize(new { shift.HospitalCenterId, shift.OpeningBalance, shift.Currency, shift.OpenedOnDeviceAtUtc }), null, ct);

        return Results.Created($"/api/v1/hospital-bookings/cash-drawer/shifts/{shift.Id}", await BuildReportAsync(db, sources, shift, center, ct));
    }

    private static async Task<IResult> GetCurrentShift(
        Guid hospitalCenterId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IEnumerable<ICashDrawerCollectionSource> sources,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var shift = await db.CashDrawerShifts.AsNoTracking()
            .FirstOrDefaultAsync(s => s.CashierUserId == currentUser.UserId && s.HospitalCenterId == hospitalCenterId &&
                                      s.TenantId == guard.StaffTenantId && s.Status == CashDrawerShiftStatus.Open, ct);
        if (shift is null)
            return ShiftNotFound(httpContext);

        var center = await db.HospitalCenters.AsNoTracking().FirstAsync(h => h.Id == shift.HospitalCenterId, ct);
        return Results.Ok(await BuildReportAsync(db, sources, shift, center, ct));
    }

    private static async Task<IResult> CloseShift(
        Guid shiftId,
        CloseCashDrawerShiftRequest request,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IEnumerable<ICashDrawerCollectionSource> sources,
        IAuditLogService auditLogService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var shift = await db.CashDrawerShifts.FirstOrDefaultAsync(s => s.Id == shiftId, ct);
        if (shift is null || !CanSee(shift, currentUser, guard))
            return ShiftNotFound(httpContext);

        var totals = await TotalsAsync(db, sources, shift.Id, ct);
        var now = DateTimeOffset.UtcNow;
        shift.Close(currentUser.UserId!.Value, totals.CashCollected, totals.CashRefunded, totals.NonCashCollected, request.CountedCash, request.Notes, now);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(ErrorResponse.Conflict("The shift was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));
        }

        await auditLogService.LogAsync(
            currentUser.UserId, shift.TenantId, ModuleNames.HospitalBookings, nameof(CashDrawerShift), shift.Id.ToString(), "CloseCashDrawerShift",
            JsonSerializer.Serialize(new { Status = nameof(CashDrawerShiftStatus.Open), shift.OpeningBalance }),
            JsonSerializer.Serialize(new { Status = shift.Status.ToString(), shift.CashCollected, shift.CashRefunded, shift.NonCashCollected, shift.ExpectedCash, shift.CountedCash, shift.Variance }),
            shift.ClosingNotes, ct);

        var center = await db.HospitalCenters.AsNoTracking().FirstAsync(h => h.Id == shift.HospitalCenterId, ct);
        return Results.Ok(await BuildReportAsync(db, sources, shift, center, ct));
    }

    private static async Task<IResult> ListShifts(
        int? pageNumber,
        int? pageSize,
        Guid? hospitalCenterId,
        Guid? cashierUserId,
        CashDrawerShiftStatus? status,
        DateTimeOffset? from,
        DateTimeOffset? to,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IEnumerable<ICashDrawerCollectionSource> sources,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var query = db.CashDrawerShifts.AsNoTracking();
        if (!guard.IsSuperAdmin)
        {
            if (guard.StaffTenantId is not { } tenantId)
                return HospitalAccessGuard.Forbidden(httpContext, "Tenant context is missing for this account.");
            query = query.Where(s => s.TenantId == tenantId);
            if (IsReception(currentUser))
                query = query.Where(s => s.CashierUserId == currentUser.UserId);
        }

        if (hospitalCenterId is { } centerId)
            query = query.Where(s => s.HospitalCenterId == centerId);
        if (cashierUserId is { } cashierId)
            query = query.Where(s => s.CashierUserId == cashierId);
        if (status is { } statusValue)
            query = query.Where(s => s.Status == statusValue);
        if (from is { } fromValue)
            query = query.Where(s => s.OpenedAtUtc >= fromValue.ToUniversalTime());
        if (to is { } toValue)
            query = query.Where(s => s.OpenedAtUtc <= toValue.ToUniversalTime());

        var page = await query.OrderByDescending(s => s.OpenedAtUtc).ThenBy(s => s.Id).ToPagedResultAsync(new OptionalPaging { PageNumber = pageNumber, PageSize = pageSize }, ct);
        return Results.Ok(PagedResult<CashDrawerShiftResponse>.Create(page.Items.Select(ToResponse).ToList(), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> GetShiftReport(
        Guid shiftId,
        int? columns,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IEnumerable<ICashDrawerCollectionSource> sources,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var shift = await db.CashDrawerShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shiftId, ct);
        if (shift is null || !CanSee(shift, currentUser, guard))
            return ShiftNotFound(httpContext);

        var center = await db.HospitalCenters.AsNoTracking().FirstAsync(h => h.Id == shift.HospitalCenterId, ct);
        return Results.Ok(await BuildReportAsync(db, sources, shift, center, ct, PrintableDocumentBuilder.ClampColumns(columns)));
    }

    private static async Task<IResult> GetShiftReportPdf(
        Guid shiftId,
        ICurrentUserService currentUser,
        HospitalAccessGuard guard,
        HospitalBookingsDbContext db,
        IEnumerable<ICashDrawerCollectionSource> sources,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var shift = await db.CashDrawerShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shiftId, ct);
        if (shift is null || !CanSee(shift, currentUser, guard))
            return ShiftNotFound(httpContext);

        var center = await db.HospitalCenters.AsNoTracking().FirstAsync(h => h.Id == shift.HospitalCenterId, ct);
        var report = await BuildReportAsync(db, sources, shift, center, ct);
        return Results.File(SimplePdfWriter.Render(report.Document), SimplePdfWriter.ContentType, $"cash-drawer-{shift.Id:N}.pdf");
    }

    // SuperAdmin reads every shift; the TenantAdmin the tenant's; Reception only its own. Anything else looks missing.
    private static bool CanSee(CashDrawerShift shift, ICurrentUserService currentUser, HospitalAccessGuard guard)
    {
        if (guard.IsSuperAdmin)
            return true;
        if (guard.StaffTenantId is not { } tenantId || shift.TenantId != tenantId)
            return false;
        return !IsReception(currentUser) || shift.CashierUserId == currentUser.UserId;
    }

    private static bool IsReception(ICurrentUserService currentUser) => string.Equals(currentUser.Role, Roles.Reception, StringComparison.OrdinalIgnoreCase);

    private sealed record ShiftTotals(
        decimal CashCollected, decimal CashRefunded, decimal NonCashCollected,
        IReadOnlyList<CashDrawerMethodLine> Collections, IReadOnlyList<CashDrawerMethodLine> Refunds,
        IReadOnlyList<CashDrawerMethodLine> Deposits, IReadOnlyList<CashDrawerMethodLine> DepositRefunds);

    // Grouped in the database: desk payments attached to the shift, and desk refunds it handed out; plus the money other
    // modules took at the same desk (Inpatient deposits and their refunds), each summed by its own module.
    private static async Task<ShiftTotals> TotalsAsync(HospitalBookingsDbContext db, IEnumerable<ICashDrawerCollectionSource> sources, Guid shiftId, CancellationToken ct)
    {
        var other = new List<CashDrawerSourceTotals>();
        foreach (var source in sources)
            other.Add(await source.GetTotalsAsync(shiftId, ct));
        var deposits = other.SelectMany(o => o.Collections).ToList();
        var depositRefunds = other.SelectMany(o => o.Refunds).ToList();
        var bookingTotals = await BookingTotalsAsync(db, shiftId, ct);
        return bookingTotals with
        {
            CashCollected = bookingTotals.CashCollected + deposits.Where(d => d.PaymentMethod == CashDrawerSourceTotals.CashMethod).Sum(d => d.Amount),
            CashRefunded = bookingTotals.CashRefunded + depositRefunds.Where(d => d.PaymentMethod == CashDrawerSourceTotals.CashMethod).Sum(d => d.Amount),
            NonCashCollected = bookingTotals.NonCashCollected + deposits.Where(d => d.PaymentMethod != CashDrawerSourceTotals.CashMethod).Sum(d => d.Amount),
            Deposits = deposits.Select(d => new CashDrawerMethodLine(d.PaymentMethod, d.Count, d.Amount)).ToList(),
            DepositRefunds = depositRefunds.Select(d => new CashDrawerMethodLine(d.PaymentMethod, d.Count, d.Amount)).ToList()
        };
    }

    private static async Task<ShiftTotals> BookingTotalsAsync(HospitalBookingsDbContext db, Guid shiftId, CancellationToken ct)
    {
        var collections = await db.Bookings.AsNoTracking()
            .Where(b => b.CashDrawerShiftId == shiftId && b.PaidAtUtc != null)
            .GroupBy(b => b.PaymentMethod)
            .Select(g => new { Method = g.Key, Count = g.Count(), Amount = g.Sum(b => b.PaidAmount) })
            .ToListAsync(ct);
        var refunds = await db.Bookings.AsNoTracking()
            .Where(b => b.RefundCashDrawerShiftId == shiftId && b.PaymentStatus == BookingPaymentStatus.RefundedAtDesk)
            .GroupBy(b => b.PaymentMethod)
            .Select(g => new { Method = g.Key, Count = g.Count(), Amount = g.Sum(b => b.PaidAmount) })
            .ToListAsync(ct);

        return new ShiftTotals(
            collections.Where(c => c.Method == BookingPaymentMethod.Cash).Sum(c => c.Amount),
            refunds.Where(r => r.Method == BookingPaymentMethod.Cash).Sum(r => r.Amount),
            collections.Where(c => c.Method is not BookingPaymentMethod.Cash and not BookingPaymentMethod.FreeFollowUp).Sum(c => c.Amount),
            collections.OrderBy(c => c.Method).Select(c => new CashDrawerMethodLine(c.Method.ToString(), c.Count, c.Amount)).ToList(),
            refunds.OrderBy(r => r.Method).Select(r => new CashDrawerMethodLine(r.Method.ToString(), r.Count, r.Amount)).ToList(),
            [],
            []);
    }

    private static async Task<CashDrawerShiftReport> BuildReportAsync(
        HospitalBookingsDbContext db, IEnumerable<ICashDrawerCollectionSource> sources, CashDrawerShift shift, HospitalCenter center, CancellationToken ct, int? columns = null)
    {
        var totals = await TotalsAsync(db, sources, shift.Id, ct);
        var isClosed = shift.Status == CashDrawerShiftStatus.Closed;
        var cashCollected = isClosed ? shift.CashCollected!.Value : totals.CashCollected;
        var cashRefunded = isClosed ? shift.CashRefunded!.Value : totals.CashRefunded;
        var expected = isClosed ? shift.ExpectedCash!.Value : shift.OpeningBalance + cashCollected - cashRefunded;

        string Money(decimal value) => $"{value.ToString("0.00", CultureInfo.InvariantCulture)} {shift.Currency}";
        var sections = new List<PrintSection>
        {
            new(null,
            [
                new PrintField("Branch", center.Name),
                new PrintField("Status", shift.Status.ToString()),
                new PrintField("Opened", shift.OpenedAtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'")),
                new PrintField("Closed", shift.ClosedAtUtc?.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'") ?? "-"),
                new PrintField("Opening balance", Money(shift.OpeningBalance))
            ]),
            new("Collections", totals.Collections.Select(c => new PrintField($"{c.PaymentMethod} ({c.Count})", Money(c.Amount))).ToList()),
            new("Desk refunds", totals.Refunds.Select(r => new PrintField($"{r.PaymentMethod} ({r.Count})", Money(r.Amount))).ToList()),
            new("Admission deposits", totals.Deposits.Select(r => new PrintField($"{r.PaymentMethod} ({r.Count})", Money(r.Amount))).ToList()),
            new("Deposit refunds", totals.DepositRefunds.Select(r => new PrintField($"{r.PaymentMethod} ({r.Count})", Money(r.Amount))).ToList()),
            new("Cash",
            [
                new PrintField("Expected cash", Money(expected)),
                new PrintField("Counted cash", shift.CountedCash is { } counted ? Money(counted) : "-"),
                new PrintField("Variance", shift.Variance is { } variance ? Money(variance) : "-")
            ])
        };

        var document = PrintableDocumentBuilder.Create(
            "CashDrawerReport", shift.Id.ToString("N")[..12].ToUpperInvariant(), "Cash drawer closing report", shift.ClosedAtUtc ?? DateTimeOffset.UtcNow,
            center.Name, center.Address, center.Phone, sections, shift.ClosingNotes, columns ?? PrintableDocumentBuilder.DefaultThermalColumns);

        return new CashDrawerShiftReport(
            ToResponse(shift),
            cashCollected,
            cashRefunded,
            isClosed ? shift.NonCashCollected!.Value : totals.NonCashCollected,
            expected,
            totals.Collections,
            totals.Refunds,
            document,
            totals.Deposits,
            totals.DepositRefunds);
    }

    private static CashDrawerShiftResponse ToResponse(CashDrawerShift s) => new(
        s.Id, s.TenantId, s.HospitalCenterId, s.CashierUserId, s.Status.ToString(), s.OpeningBalance, s.Currency, s.OpenedAtUtc, s.OpenedOnDeviceAtUtc,
        s.ClosedAtUtc, s.ClosedByUserId, s.CashCollected, s.CashRefunded, s.NonCashCollected, s.ExpectedCash, s.CountedCash, s.Variance, s.ClosingNotes);

    private static IResult ShiftNotFound(HttpContext httpContext)
        => HospitalAccessGuard.NotFound(httpContext, "The cash drawer shift could not be found.", "CASH_DRAWER_SHIFT_NOT_FOUND");

    private static IResult ShiftAlreadyOpen(HttpContext httpContext)
        => Results.Conflict(ErrorResponse.Conflict("You already have an open cash drawer shift at this branch.", code: "CASH_DRAWER_SHIFT_ALREADY_OPEN", traceId: httpContext.TraceIdentifier));
}

public sealed record OpenCashDrawerShiftRequest(Guid HospitalCenterId, decimal OpeningBalance, Guid? Id = null, DateTimeOffset? OpenedOnDeviceAtUtc = null);

public sealed record CloseCashDrawerShiftRequest(decimal CountedCash, string? Notes = null);

public sealed record CashDrawerMethodLine(string PaymentMethod, int Count, decimal Amount);

public sealed record CashDrawerShiftResponse(
    Guid Id,
    Guid TenantId,
    Guid HospitalCenterId,
    Guid CashierUserId,
    string Status,
    decimal OpeningBalance,
    string Currency,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? OpenedOnDeviceAtUtc,
    DateTimeOffset? ClosedAtUtc,
    Guid? ClosedByUserId,
    decimal? CashCollected,
    decimal? CashRefunded,
    decimal? NonCashCollected,
    decimal? ExpectedCash,
    decimal? CountedCash,
    decimal? Variance,
    string? ClosingNotes);

public sealed record CashDrawerShiftReport(
    CashDrawerShiftResponse Shift,
    decimal CashCollected,
    decimal CashRefunded,
    decimal NonCashCollected,
    decimal ExpectedCash,
    IReadOnlyList<CashDrawerMethodLine> Collections,
    IReadOnlyList<CashDrawerMethodLine> Refunds,
    PrintableDocument Document,
    IReadOnlyList<CashDrawerMethodLine>? Deposits = null,
    IReadOnlyList<CashDrawerMethodLine>? DepositRefunds = null);
