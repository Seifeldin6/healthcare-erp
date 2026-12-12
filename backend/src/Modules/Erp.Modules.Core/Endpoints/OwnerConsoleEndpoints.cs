using System.Globalization;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Billing;
using Erp.Modules.Core.Services.OwnerConsole;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Exports;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Endpoints;

// Platform owner console (SuperAdmin only). Responses carry tenant and consultant business data and aggregates only:
// no patient rows, names, contacts or clinical fields, and no text written by tenant staff except branch names
// (owner decision V-09). Usage is shown as monthly totals per tenant with no patient, doctor or clinical dimension.
public static class OwnerConsoleEndpoints
{
    public const int MaxChurnDays = 366;
    public const int DetailPaymentsPageSize = 20;
    public const int DetailNotesCount = 50;

    public static IEndpointRouteBuilder MapOwnerConsoleEndpoints(this IEndpointRouteBuilder app)
    {
        var console = app.MapGroup("/api/admin/console").RequireAuthorization(Policies.SuperAdmin);

        console.MapGet("/summary", GetSummary)
            .WithName("GetConsoleSummary")
            .WithSummary("Subscriber counts per type and status, health, revenue and churn headline figures.")
            .Produces<ConsoleSummaryResponse>(StatusCodes.Status200OK);

        console.MapGet("/subscribers", GetSubscribers)
            .WithName("GetConsoleSubscribers")
            .WithSummary("Tenants, consultants or pharmacies with status, modules, expiry, last payment, activity and health.")
            .Produces<PagedResult<SubscriberRow>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        console.MapGet("/subscribers/export", ExportSubscribers)
            .WithName("ExportConsoleSubscribers")
            .WithSummary("The subscriber list with the same filters as CSV or XLSX; audited.")
            .WithErrorCodes("EXPORT_TOO_LARGE")
            .Produces<byte[]>(StatusCodes.Status200OK, "text/csv", TabularFormats.ContentType(TabularFormat.Xlsx))
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        console.MapGet("/tenants/{tenantId:guid}", GetTenantDetail)
            .WithName("GetConsoleTenantDetail")
            .WithSummary("Tenant profile, contacts, branches, staff counts, subscription, payments, 12 months of usage, health and notes.")
            .WithErrorCodes("TENANT_NOT_FOUND")
            .Produces<TenantConsoleDetailResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        console.MapPost("/tenants/{tenantId:guid}/contacts", CreateContact)
            .WithName("CreateTenantContact")
            .WithErrorCodes("TENANT_NOT_FOUND")
            .Produces<TenantContactResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        console.MapPut("/tenants/{tenantId:guid}/contacts/{contactId:guid}", UpdateContact)
            .WithName("UpdateTenantContact")
            .WithErrorCodes("CONTACT_NOT_FOUND")
            .Produces<TenantContactResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        console.MapDelete("/tenants/{tenantId:guid}/contacts/{contactId:guid}", DeleteContact)
            .WithName("DeleteTenantContact")
            .WithErrorCodes("CONTACT_NOT_FOUND")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        console.MapGet("/subscribers/{type}/{subscriberId:guid}/notes", GetNotes)
            .WithName("GetSubscriberNotes")
            .WithErrorCodes("SUBSCRIBER_NOT_FOUND")
            .Produces<PagedResult<SubscriberNoteResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        console.MapPost("/subscribers/{type}/{subscriberId:guid}/notes", AddNote)
            .WithName("AddSubscriberNote")
            .WithSummary("Appends an internal note (no edit or delete; a correction is a new note). Notes must not contain patient data.")
            .WithErrorCodes("SUBSCRIBER_NOT_FOUND")
            .Produces<SubscriberNoteResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        console.MapGet("/reports/churn", GetChurnReport)
            .WithName("GetConsoleChurnReport")
            .WithSummary("Logo and revenue churn per calendar month (UTC).")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<ChurnReportResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        console.MapGet("/reports/churn/export", ExportChurnReport)
            .WithName("ExportConsoleChurnReport")
            .WithSummary("The churn report as CSV or XLSX; audited.")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<byte[]>(StatusCodes.Status200OK, "text/csv", TabularFormats.ContentType(TabularFormat.Xlsx))
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<IResult> GetSummary(
        CoreDbContext db,
        IConsultantMetricsReader consultants,
        IOptions<BillingOptions> billing,
        IOptions<OwnerConsoleOptions> options,
        PaymentOptions payments,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var grace = billing.Value.GraceDays;
        var console = options.Value;

        var statusCounts = await (
                from t in db.Tenants.AsNoTracking()
                join s in TenantSubscriptionQueries.Summaries(db, now, grace) on t.Id equals s.TenantId
                group s by s.Status into g
                select new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, ct);

        var rows = OwnerConsoleQueries.Tenants(db, now, grace, console);
        var atRisk = await OwnerConsoleQueries.Filter(rows, db, Filter(atRisk: true), now, console).CountAsync(ct);
        var overdue = await rows.CountAsync(r => r.OverdueModules > 0, ct);
        var renewals = await rows.CountAsync(r => r.RenewalDue, ct);
        var inactive = await OwnerConsoleQueries.Filter(rows, db, Filter(inactiveDays: console.AtRiskInactiveDays), now, console).CountAsync(ct);

        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var previousMonthStart = monthStart.AddMonths(-1);
        var recorded = db.SubscriptionPayments.AsNoTracking().Where(p => p.Status == SubscriptionPaymentStatus.Recorded);
        var thisMonth = await recorded.Where(p => p.ReceivedAtUtc >= monthStart && p.ReceivedAtUtc < monthStart.AddMonths(1)).SumAsync(p => (decimal?)p.AmountReceived, ct) ?? 0m;
        var previousMonth = await recorded.Where(p => p.ReceivedAtUtc >= previousMonthStart && p.ReceivedAtUtc < monthStart).SumAsync(p => (decimal?)p.AmountReceived, ct) ?? 0m;
        var expected = await BillingEndpoints.ExpectedMonthlyTotalAsync(db, now, grace, ct);

        var churn = (await OwnerConsoleQueries.ChurnByMonthAsync(db, [previousMonthStart], now, grace, console.ChurnAfterDays, ct)).Single();

        var withoutRate = await db.Users.AsNoTracking()
            .CountAsync(u => u.Role == UserRole.Consultant && !db.ConsultantCommissionRates.Any(r => r.ConsultantUserId == u.Id && r.EffectiveFromUtc <= now), ct);
        var commissionThisMonth = -(await db.ConsultantLedgerEntries.AsNoTracking()
            .Where(e => e.CreatedAt >= monthStart && (e.EntryType == LedgerEntryType.Commission || e.EntryType == LedgerEntryType.CommissionReversal))
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m);
        var pendingBalances = await db.ConsultantLedgerEntries.AsNoTracking().Where(e => e.State == LedgerEntryState.Pending).SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;
        var availableBalances = await db.ConsultantLedgerEntries.AsNoTracking().Where(e => e.State == LedgerEntryState.Available).SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;
        var failedSince = now.AddDays(-30);
        var failedPayouts = await db.ConsultantPayouts.AsNoTracking().CountAsync(p => p.Status == PayoutStatus.Failed && p.FailedAtUtc >= failedSince, ct);
        var reviewPayouts = await db.ConsultantPayouts.AsNoTracking().CountAsync(p => p.Status == PayoutStatus.RequiresManualReview, ct);

        return Results.Ok(new ConsoleSummaryResponse(
            now,
            new TenantSubscriberSummary(
                statusCounts.Values.Sum(),
                statusCounts.GetValueOrDefault(nameof(SubscriptionStatus.Active)),
                statusCounts.GetValueOrDefault(nameof(SubscriptionStatus.Pending)),
                statusCounts.GetValueOrDefault(nameof(SubscriptionStatus.Suspended)),
                statusCounts.GetValueOrDefault(nameof(SubscriptionStatus.Expired)),
                atRisk,
                overdue,
                renewals,
                inactive),
            await consultants.GetSubscriptionMetricsAsync(ct),
            new PharmacySubscriberSummary(0),
            new RevenueHeadline(payments.Currency, thisMonth, previousMonth, expected),
            MapChurnMonth(churn, now, console.ChurnAfterDays),
            new ConsultantPayoutSummary(payments.Currency, withoutRate, commissionThisMonth, pendingBalances, availableBalances, failedPayouts, reviewPayouts)));
    }

    private static async Task<IResult> GetSubscribers(
        [AsParameters] ConsoleSubscriberQuery query,
        CoreDbContext db,
        IConsultantMetricsReader consultants,
        IOptions<BillingOptions> billing,
        IOptions<OwnerConsoleOptions> options,
        PaymentOptions payments,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var pageNumber = Math.Max(1, query.PageNumber ?? 1);
        var pageSize = Math.Clamp(query.PageSize ?? OptionalPaging.DefaultPageSize, 1, PagedRequest.MaxPageSize);

        return Results.Ok(query.SubscriberTypeOrDefault() switch
        {
            SubscriberType.Consultant => await ListConsultantsAsync(db, consultants, query, pageNumber, pageSize, now, ct),
            SubscriberType.Pharmacy => PagedResult<SubscriberRow>.Create([], 0, pageNumber, pageSize),
            _ => await ListTenantsAsync(db, query, pageNumber, pageSize, exportLimit: null, now, billing.Value, options.Value, payments.Currency, ct)
        });
    }

    private static async Task<IResult> ExportSubscribers(
        [AsParameters] ConsoleSubscriberQuery query,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IConsultantMetricsReader consultants,
        ITabularExporter exporter,
        IOptions<BillingOptions> billing,
        IOptions<OwnerConsoleOptions> options,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var max = Math.Max(1, options.Value.MaxExportRows);
        var type = query.SubscriberTypeOrDefault();
        var page = type switch
        {
            SubscriberType.Consultant => await ListConsultantsAsync(db, consultants, query, 1, max, now, ct),
            SubscriberType.Pharmacy => PagedResult<SubscriberRow>.Create([], 0, 1, max),
            _ => await ListTenantsAsync(db, query, 1, max, exportLimit: max, now, billing.Value, options.Value, payments.Currency, ct)
        };
        if (page.TotalCount > max)
            return ExportTooLarge(httpContext, page.TotalCount, max);

        var table = new TabularTable($"{type} subscribers", SubscriberColumns, page.Items.Select(SubscriberCells).ToList());
        return await ExportAsync(db, exporter, currentUser, table, query.FormatOrDefault(), "subscribers",
            new { Type = type.ToString(), query.Status, query.Module, query.Plan, query.ExpiringWithinDays, query.Overdue, query.InactiveDays, query.AtRisk, query.Search, query.Sort },
            $"subscribers-{type.ToString().ToLowerInvariant()}-{now:yyyyMMdd}", ct);
    }

    private static async Task<PagedResult<SubscriberRow>> ListTenantsAsync(
        CoreDbContext db,
        ConsoleSubscriberQuery query,
        int pageNumber,
        int pageSize,
        int? exportLimit,
        DateTimeOffset now,
        BillingOptions billing,
        OwnerConsoleOptions options,
        string currency,
        CancellationToken ct)
    {
        var rows = OwnerConsoleQueries.Tenants(db, now, billing.GraceDays, options);
        rows = OwnerConsoleQueries.Filter(rows, db, new TenantConsoleFilter(
            query.Status, query.Module, query.Plan, query.ExpiringWithinDays, query.Overdue, query.InactiveDays, query.AtRisk, query.Search), now, options);
        rows = OwnerConsoleQueries.Sort(rows, query.Sort);

        var total = await rows.CountAsync(ct);
        // An export over the limit is refused before any row is loaded.
        if (exportLimit is { } limit && total > limit)
            return PagedResult<SubscriberRow>.Create([], total, pageNumber, pageSize);

        var items = await rows.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return PagedResult<SubscriberRow>.Create(await MapTenantRowsAsync(db, items, now, options, currency, ct), total, pageNumber, pageSize);
    }

    private static async Task<List<SubscriberRow>> MapTenantRowsAsync(
        CoreDbContext db, IReadOnlyList<TenantConsoleRow> rows, DateTimeOffset now, OwnerConsoleOptions options, string currency, CancellationToken ct)
    {
        var subscriptionIds = rows.Select(r => r.SubscriptionId).ToList();
        var modules = (await db.TenantSubscriptionModules.AsNoTracking()
                .Where(m => subscriptionIds.Contains(m.TenantSubscriptionId))
                .Select(m => new { m.TenantSubscriptionId, m.ModuleName, m.State, m.PaidThroughUtc })
                .ToListAsync(ct))
            .ToLookup(m => m.TenantSubscriptionId);

        var tenantIds = rows.Select(r => r.TenantId).ToList();
        var contacts = await db.TenantContacts.AsNoTracking()
            .Where(c => tenantIds.Contains(c.TenantId) && c.IsPrimary)
            .Select(c => new { c.TenantId, c.Name, c.Email, c.Phone })
            .ToDictionaryAsync(c => c.TenantId, ct);

        return rows.Select(r =>
        {
            var health = OwnerConsoleQueries.Health(r, now, options);
            var contact = contacts.GetValueOrDefault(r.TenantId);
            return new SubscriberRow(
                nameof(SubscriberType.Tenant),
                r.TenantId,
                r.Name,
                r.Status,
                r.IsActive,
                r.CreatedAtUtc,
                r.ExpiresAtUtc,
                r.LastActivityAtUtc,
                health.DaysSinceLastActivity,
                contact?.Name,
                contact?.Email,
                contact?.Phone,
                r.TenantType.ToString(),
                r.PlanCode,
                modules[r.SubscriptionId]
                    .OrderBy(m => m.ModuleName)
                    .Select(m => new SubscriberModuleState(m.ModuleName, m.State.ToString(), m.PaidThroughUtc))
                    .ToList(),
                r.LastPaymentAtUtc,
                r.LastPaymentAmount,
                currency,
                health,
                null,
                null,
                null,
                null,
                null,
                null);
        }).ToList();
    }

    // Search and inactivity are resolved against Core's users first; the consultant profile data comes from the
    // Consultations module through IConsultantMetricsReader (no cross-module query).
    private static async Task<PagedResult<SubscriberRow>> ListConsultantsAsync(
        CoreDbContext db,
        IConsultantMetricsReader reader,
        ConsoleSubscriberQuery query,
        int pageNumber,
        int pageSize,
        DateTimeOffset now,
        CancellationToken ct)
    {
        List<Guid>? userIds = null;
        if (!string.IsNullOrWhiteSpace(query.Search) || query.InactiveDays.HasValue)
        {
            var users = db.Users.AsNoTracking().Where(u => u.Role == UserRole.Consultant);
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var pattern = OwnerConsoleQueries.LikePattern(query.Search);
                users = users.Where(u => EF.Functions.ILike(u.FullName, pattern) ||
                                         EF.Functions.ILike(u.Email, pattern) ||
                                         EF.Functions.ILike(u.PhoneNumber, pattern));
            }

            if (query.InactiveDays is { } inactiveDays)
            {
                var cutoff = now.AddDays(-inactiveDays);
                users = users.Where(u => (u.LastSignInAtUtc ?? u.CreatedAtUtc) < cutoff);
            }

            userIds = await users.Select(u => u.Id).ToListAsync(ct);
        }

        var descending = string.IsNullOrWhiteSpace(query.Sort) || OwnerConsoleQueries.ParseSort(query.Sort, "createdat").Descending;
        var page = await reader.ListConsultantSubscribersAsync(
            new ConsultantSubscriberQuery(
                string.IsNullOrWhiteSpace(query.Status) ? null : Enum.Parse<ConsultantAccountStatus>(query.Status, ignoreCase: true),
                userIds,
                descending,
                pageNumber,
                pageSize,
                now),
            ct);

        var pageUserIds = page.Items.Select(i => i.UserId).ToList();
        var accounts = await db.Users.AsNoTracking()
            .Where(u => pageUserIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email, u.PhoneNumber, u.IsActive, u.LastSignInAtUtc })
            .ToDictionaryAsync(u => u.Id, ct);
        // The commission rate in effect now, per consultant (null: not set, so the consultant cannot be paid in the app).
        var commission = (await db.ConsultantCommissionRates.AsNoTracking()
                .Where(r => pageUserIds.Contains(r.ConsultantUserId) && r.EffectiveFromUtc <= now)
                .Select(r => new { r.ConsultantUserId, r.EffectiveFromUtc, r.Percent })
                .ToListAsync(ct))
            .GroupBy(r => r.ConsultantUserId)
            .ToDictionary(g => g.Key, g => g.MaxBy(r => r.EffectiveFromUtc)!.Percent);
        var tenantIds = page.Items.Where(i => i.TenantId.HasValue).Select(i => i.TenantId!.Value).Distinct().ToList();
        var tenantNames = await db.Tenants.AsNoTracking()
            .Where(t => tenantIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        var rows = page.Items.Select(i =>
        {
            var account = accounts.GetValueOrDefault(i.UserId);
            return new SubscriberRow(
                nameof(SubscriberType.Consultant),
                i.UserId,
                account?.FullName ?? string.Empty,
                i.AccountStatus,
                account?.IsActive ?? false,
                i.CreatedAtUtc,
                null,
                account?.LastSignInAtUtc,
                account?.LastSignInAtUtc is { } at ? (int)Math.Floor((now - at).TotalDays) : null,
                account?.FullName,
                account?.Email,
                account?.PhoneNumber,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                i.Specialization,
                i.VerificationStatus,
                i.IsAvailableForRequests,
                i.TenantId,
                i.TenantId is { } tenantId ? tenantNames.GetValueOrDefault(tenantId) : null,
                i.ConsultationsCompletedLast30Days,
                commission.TryGetValue(i.UserId, out var percent) ? percent : null,
                i.StatusReason);
        }).ToList();

        return PagedResult<SubscriberRow>.Create(rows, page.TotalCount, page.PageNumber, page.PageSize);
    }

    private static async Task<IResult> GetTenantDetail(
        Guid tenantId,
        CoreDbContext db,
        IBranchDirectory branches,
        IOptions<BillingOptions> billing,
        IOptions<OwnerConsoleOptions> options,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var row = await OwnerConsoleQueries.Tenants(db, now, billing.Value.GraceDays, options.Value).FirstOrDefaultAsync(r => r.TenantId == tenantId, ct);
        var subscription = row is null ? null : await BillingEndpoints.BuildSubscriptionResponseAsync(db, tenantId, billing.Value, payments.Currency, now, ct);
        if (row is null || subscription is null)
            return TenantNotFound(httpContext);

        var contacts = await db.TenantContacts.AsNoTracking()
            .Where(c => c.TenantId == tenantId)
            .OrderByDescending(c => c.IsPrimary)
            .ThenBy(c => c.Name)
            .Select(c => new TenantContactResponse(c.Id, c.TenantId, c.Name, c.Title, c.Phone, c.Email, c.IsPrimary, c.CreatedAt, c.UpdatedAt))
            .ToListAsync(ct);

        var staff = (await db.Users.AsNoTracking()
                .Where(u => u.TenantId == tenantId && u.Role != UserRole.Patient)
                .GroupBy(u => new { u.Role, u.IsActive })
                .Select(g => new { g.Key.Role, g.Key.IsActive, Count = g.Count() })
                .ToListAsync(ct))
            .GroupBy(x => x.Role)
            .OrderBy(g => g.Key.ToString(), StringComparer.Ordinal)
            .Select(g => new StaffRoleCount(g.Key.ToString(), g.Where(x => x.IsActive).Sum(x => x.Count), g.Where(x => !x.IsActive).Sum(x => x.Count)))
            .ToList();

        var payments20 = await BillingEndpoints.ListPaymentsAsync(
            db, tenantId, new PagedRequest { PageNumber = 1, PageSize = DetailPaymentsPageSize }, payments.Currency, includeInternalNotes: true, ct);

        var notes = await NotesQuery(db, SubscriberType.Tenant, tenantId).Take(DetailNotesCount).ToListAsync(ct);
        var notesTotal = await db.SubscriberNotes.AsNoTracking().CountAsync(n => n.SubscriberType == SubscriberType.Tenant && n.SubscriberId == tenantId, ct);

        return Results.Ok(new TenantConsoleDetailResponse(
            new TenantConsoleProfile(
                row.TenantId,
                row.Name,
                row.TenantType.ToString(),
                row.IsActive,
                row.CreatedAtUtc,
                row.Status,
                row.PlanCode,
                row.ExpiresAtUtc,
                row.LastPaymentAtUtc,
                row.LastPaymentAmount,
                payments.Currency,
                row.LastActivityAtUtc),
            contacts,
            await branches.ListBranchesAsync(tenantId, ct),
            staff,
            subscription,
            payments20,
            await MonthlyUsageAsync(db, tenantId, now, ct),
            OwnerConsoleQueries.Health(row, now, options.Value),
            notes,
            notesTotal));
    }

    // The last 12 calendar months (UTC), the current one included; months without snapshot rows are zero.
    private static async Task<IReadOnlyList<MonthlyUsage>> MonthlyUsageAsync(CoreDbContext db, Guid tenantId, DateTimeOffset now, CancellationToken ct)
    {
        var currentMonth = new DateOnly(now.UtcDateTime.Year, now.UtcDateTime.Month, 1);
        var firstMonth = currentMonth.AddMonths(-11);

        var grouped = await db.TenantUsageDaily.AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.UsageDate >= firstMonth)
            .GroupBy(u => new { u.UsageDate.Year, u.UsageDate.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                PeakActiveStaff = g.Max(x => x.ActiveStaffUsers),
                SignIns = g.Sum(x => x.SignIns),
                Bookings = g.Sum(x => x.BookingsCreated),
                Visits = g.Sum(x => x.VisitsCompleted),
                Consultations = g.Sum(x => x.ConsultationsCompleted),
                Storage = g.Max(x => x.StorageBytes),
                Days = g.Count()
            })
            .ToListAsync(ct);

        return Enumerable.Range(0, 12)
            .Select(i => firstMonth.AddMonths(i))
            .Select(month =>
            {
                var g = grouped.FirstOrDefault(x => x.Year == month.Year && x.Month == month.Month);
                return new MonthlyUsage(
                    month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    g?.PeakActiveStaff ?? 0,
                    g?.SignIns ?? 0,
                    g?.Bookings ?? 0,
                    g?.Visits ?? 0,
                    g?.Consultations ?? 0,
                    g?.Storage ?? 0,
                    g?.Days ?? 0);
            })
            .ToList();
    }

    private static async Task<IResult> CreateContact(
        Guid tenantId,
        TenantContactRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId, ct))
            return TenantNotFound(httpContext);

        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.IsPrimary)
            await ClearPrimaryContactAsync(db, tenantId, null, now, ct);

        var contact = TenantContact.Create(Guid.NewGuid(), tenantId, request.Name, request.Title, request.Phone, request.Email, request.IsPrimary, now);
        db.TenantContacts.Add(contact);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(TenantContact), contact.Id.ToString(), AuditActionType.CreateTenantContact,
            null, JsonSerializer.Serialize(MapContact(contact)), request.Reason?.Trim()));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Results.Created($"/api/v1/admin/console/tenants/{tenantId}", MapContact(contact));
    }

    private static async Task<IResult> UpdateContact(
        Guid tenantId,
        Guid contactId,
        TenantContactRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var contact = await db.TenantContacts.FirstOrDefaultAsync(c => c.Id == contactId && c.TenantId == tenantId, ct);
        if (contact is null)
            return ContactNotFound(httpContext);

        var now = DateTimeOffset.UtcNow;
        var oldJson = JsonSerializer.Serialize(MapContact(contact));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.IsPrimary && !contact.IsPrimary)
            await ClearPrimaryContactAsync(db, tenantId, contact.Id, now, ct);

        contact.Update(request.Name, request.Title, request.Phone, request.Email, request.IsPrimary, now);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(TenantContact), contact.Id.ToString(), AuditActionType.UpdateTenantContact,
            oldJson, JsonSerializer.Serialize(MapContact(contact)), request.Reason?.Trim()));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Results.Ok(MapContact(contact));
    }

    private static async Task<IResult> DeleteContact(
        Guid tenantId,
        Guid contactId,
        [FromQuery] string? reason,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (reason is { Length: > 1000 })
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Reason must be at most 1000 characters.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));
        }

        var contact = await db.TenantContacts.FirstOrDefaultAsync(c => c.Id == contactId && c.TenantId == tenantId, ct);
        if (contact is null)
            return ContactNotFound(httpContext);

        var oldJson = JsonSerializer.Serialize(MapContact(contact));
        contact.Remove(DateTimeOffset.UtcNow, currentUser.UserId?.ToString());
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(TenantContact), contact.Id.ToString(), AuditActionType.DeleteTenantContact,
            oldJson, null, reason?.Trim()));
        await db.SaveChangesAsync(ct);

        return Results.NoContent();
    }

    // The previous primary contact is cleared and saved first, so the one-primary index never sees two.
    private static async Task ClearPrimaryContactAsync(CoreDbContext db, Guid tenantId, Guid? exceptContactId, DateTimeOffset now, CancellationToken ct)
    {
        var primaries = await db.TenantContacts.Where(c => c.TenantId == tenantId && c.IsPrimary && c.Id != exceptContactId).ToListAsync(ct);
        foreach (var primary in primaries)
            primary.ClearPrimary(now);
        await db.SaveChangesAsync(ct);
    }

    private static async Task<IResult> GetNotes(
        string type,
        Guid subscriberId,
        [AsParameters] OptionalPaging paging,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!TryParseSubscriberType(type, out var subscriberType) || !await SubscriberExistsAsync(db, subscriberType, subscriberId, ct))
            return SubscriberNotFound(httpContext);

        return Results.Ok(await NotesQuery(db, subscriberType, subscriberId).ToPagedResultAsync(paging, ct));
    }

    private static async Task<IResult> AddNote(
        string type,
        Guid subscriberId,
        AddSubscriberNoteRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!TryParseSubscriberType(type, out var subscriberType) || !await SubscriberExistsAsync(db, subscriberType, subscriberId, ct))
            return SubscriberNotFound(httpContext);

        var authorId = currentUser.UserId ?? Guid.Empty;
        var note = SubscriberNote.Create(subscriberType, subscriberId, authorId, request.Body, DateTimeOffset.UtcNow);
        db.SubscriberNotes.Add(note);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            subscriberType == SubscriberType.Tenant ? subscriberId : null,
            ModuleNames.Core,
            nameof(SubscriberNote),
            note.Id.ToString(),
            AuditActionType.AddSubscriberNote,
            null,
            JsonSerializer.Serialize(new { SubscriberType = subscriberType.ToString(), SubscriberId = subscriberId, note.Body.Length }),
            null));
        await db.SaveChangesAsync(ct);

        var author = await db.Users.AsNoTracking().Where(u => u.Id == authorId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return Results.Created(
            $"/api/v1/admin/console/subscribers/{subscriberType}/{subscriberId}/notes",
            new SubscriberNoteResponse(note.Id, subscriberType.ToString(), subscriberId, authorId, author, note.Body, note.CreatedAt));
    }

    private static IQueryable<SubscriberNoteResponse> NotesQuery(CoreDbContext db, SubscriberType type, Guid subscriberId)
        => from n in db.SubscriberNotes.AsNoTracking()
           where n.SubscriberType == type && n.SubscriberId == subscriberId
           join u in db.Users.IgnoreQueryFilters().AsNoTracking() on n.AuthorUserId equals u.Id into authors
           from u in authors.DefaultIfEmpty()
           orderby n.CreatedAt descending, n.Id
           select new SubscriberNoteResponse(n.Id, n.SubscriberType.ToString(), n.SubscriberId, n.AuthorUserId, u == null ? null : u.FullName, n.Body, n.CreatedAt);

    private static async Task<bool> SubscriberExistsAsync(CoreDbContext db, SubscriberType type, Guid id, CancellationToken ct)
        => type switch
        {
            SubscriberType.Tenant => await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == id, ct),
            SubscriberType.Consultant => await db.Users.AsNoTracking().AnyAsync(u => u.Id == id && u.Role == UserRole.Consultant, ct),
            _ => false
        };

    private static bool TryParseSubscriberType(string value, out SubscriberType type)
        => Enum.TryParse(value, ignoreCase: true, out type) && Enum.IsDefined(type);

    private static async Task<IResult> GetChurnReport(
        DateTimeOffset? from,
        DateTimeOffset? to,
        CoreDbContext db,
        IOptions<BillingOptions> billing,
        IOptions<OwnerConsoleOptions> options,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var report = await BuildChurnReportAsync(db, from, to, billing.Value, options.Value, payments.Currency, ct);
        return report is null ? InvalidChurnRange(httpContext) : Results.Ok(report);
    }

    private static async Task<IResult> ExportChurnReport(
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? format,
        ICurrentUserService currentUser,
        CoreDbContext db,
        ITabularExporter exporter,
        IOptions<BillingOptions> billing,
        IOptions<OwnerConsoleOptions> options,
        PaymentOptions payments,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!TryParseFormat(format, out var tabularFormat))
            return InvalidFormat(httpContext);

        var report = await BuildChurnReportAsync(db, from, to, billing.Value, options.Value, payments.Currency, ct);
        if (report is null)
            return InvalidChurnRange(httpContext);

        var table = new TabularTable(
            "Churn",
            ["Month", "SubscribedAtStart", "Churned", "LogoChurnRatePercent", "MonthlyIncomeAtStart", "ChurnedMonthlyIncome", "RevenueChurnRatePercent", "Currency", "IsFinal"],
            report.Months.Select(m => (IReadOnlyList<object?>)
            [
                m.Month, m.SubscribedAtStart, m.Churned, m.LogoChurnRatePercent, m.MonthlyIncomeAtStart, m.ChurnedMonthlyIncome,
                m.RevenueChurnRatePercent, report.Currency, m.IsFinal
            ]).ToList());
        return await ExportAsync(db, exporter, currentUser, table, tabularFormat, "churn",
            new { report.FromUtc, report.ToUtc }, $"churn-{report.FromUtc:yyyyMM}-{report.ToUtc:yyyyMM}", ct);
    }

    private static async Task<ChurnReportResponse?> BuildChurnReportAsync(
        CoreDbContext db, DateTimeOffset? from, DateTimeOffset? to, BillingOptions billing, OwnerConsoleOptions options, string currency, CancellationToken ct)
    {
        if (from is null || to is null || to <= from || (to.Value - from.Value).TotalDays > MaxChurnDays)
            return null;

        var start = from.Value.ToUniversalTime();
        var end = to.Value.ToUniversalTime();
        var months = new List<DateTimeOffset>();
        for (var month = new DateTimeOffset(start.Year, start.Month, 1, 0, 0, 0, TimeSpan.Zero); month < end; month = month.AddMonths(1))
            months.Add(month);

        var now = DateTimeOffset.UtcNow;
        var rows = await OwnerConsoleQueries.ChurnByMonthAsync(db, months, now, billing.GraceDays, options.ChurnAfterDays, ct);
        var mapped = rows.Select(r => MapChurnMonth(r, now, options.ChurnAfterDays)).ToList();
        return new ChurnReportResponse(start, end, options.ChurnAfterDays, currency, mapped.Sum(m => m.Churned), mapped.Sum(m => m.ChurnedMonthlyIncome), mapped);
    }

    private static ChurnMonthRow MapChurnMonth(OwnerConsoleQueries.ChurnSqlRow row, DateTimeOffset now, int churnAfterDays)
    {
        var monthStart = row.MonthStart.ToUniversalTime();
        return new ChurnMonthRow(
            monthStart.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            monthStart,
            row.SubscribedAtStart,
            row.Churned,
            row.SubscribedAtStart > 0 ? decimal.Round(row.Churned * 100m / row.SubscribedAtStart, 1) : null,
            decimal.Round(row.MonthlyIncomeAtStart, 2),
            decimal.Round(row.ChurnedMonthlyIncome, 2),
            row.MonthlyIncomeAtStart > 0 ? decimal.Round(row.ChurnedMonthlyIncome * 100m / row.MonthlyIncomeAtStart, 1) : null,
            monthStart.AddMonths(1).AddDays(churnAfterDays) <= now);
    }

    private static async Task<IResult> ExportAsync(
        CoreDbContext db,
        ITabularExporter exporter,
        ICurrentUserService currentUser,
        TabularTable table,
        TabularFormat format,
        string export,
        object filters,
        string fileName,
        CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        if (format == TabularFormat.Xlsx)
            await exporter.WriteXlsxAsync(table, buffer, ct);
        else
            await exporter.WriteCsvAsync(table, buffer, ct);

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, null, ModuleNames.Core, "OwnerConsole", export, AuditActionType.ExportConsoleData,
            null, JsonSerializer.Serialize(new { Export = export, Format = format.ToString(), Rows = table.Rows.Count, Filters = filters }), null));
        await db.SaveChangesAsync(ct);

        return Results.File(buffer.ToArray(), TabularFormats.ContentType(format), $"{fileName}.{TabularFormats.Extension(format)}");
    }

    private static readonly IReadOnlyList<string> SubscriberColumns =
    [
        "Type", "Id", "Name", "Status", "AccountActive", "TenantType", "Plan", "Modules", "ExpiresAtUtc", "LastPaymentAtUtc",
        "LastPaymentAmount", "Currency", "LastActivityAtUtc", "DaysSinceLastActivity", "AtRisk", "HealthFlags", "UsageTrendPercent",
        "Specialization", "VerificationStatus", "AffiliatedTenant", "ConsultationsCompletedLast30Days", "CommissionPercent", "ContactName",
        "ContactEmail", "ContactPhone", "CreatedAtUtc"
    ];

    private static IReadOnlyList<object?> SubscriberCells(SubscriberRow r) =>
    [
        r.Type, r.Id.ToString(), r.Name, r.Status, r.IsActive, r.TenantType, r.Plan,
        r.Modules is null ? null : string.Join("; ", r.Modules.Select(m => m.PaidThroughUtc is { } paid ? $"{m.Module}:{m.State}:{paid:yyyy-MM-dd}" : $"{m.Module}:{m.State}")),
        r.ExpiresAtUtc, r.LastPaymentAtUtc, r.LastPaymentAmount, r.Currency, r.LastActivityAtUtc, r.DaysSinceLastActivity,
        r.Health?.AtRisk, r.Health is null ? null : string.Join("; ", r.Health.Flags), r.Health?.UsageTrendPercent,
        r.Specialization, r.VerificationStatus, r.AffiliatedTenantName, r.ConsultationsCompletedLast30Days, r.CommissionPercent,
        r.ContactName, r.ContactEmail, r.ContactPhone, r.CreatedAtUtc
    ];

    private static TenantConsoleFilter Filter(bool? atRisk = null, int? inactiveDays = null)
        => new(null, null, null, null, null, inactiveDays, atRisk, null);

    private static bool TryParseFormat(string? value, out TabularFormat format)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            format = TabularFormat.Csv;
            return true;
        }

        return TabularFormats.TryParse(value, out format);
    }

    private static TenantContactResponse MapContact(TenantContact c)
        => new(c.Id, c.TenantId, c.Name, c.Title, c.Phone, c.Email, c.IsPrimary, c.CreatedAt, c.UpdatedAt);

    private static IResult TenantNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult ContactNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The contact could not be found for this tenant.", code: "CONTACT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult SubscriberNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The subscriber could not be found.", code: "SUBSCRIBER_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult InvalidChurnRange(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest(
            $"from and to are required, to must be after from, and the range is at most {MaxChurnDays} days.", code: "INVALID_DATE_RANGE", traceId: httpContext.TraceIdentifier));

    private static IResult InvalidFormat(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest("format must be csv or xlsx.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

    private static IResult ExportTooLarge(HttpContext httpContext, int rows, int max)
        => Results.BadRequest(ErrorResponse.BadRequest(
            $"The export has {rows} rows; at most {max} can be exported at once. Narrow the filters.", code: "EXPORT_TOO_LARGE", traceId: httpContext.TraceIdentifier));

    // Query string of the subscriber list and its export. Type defaults to Tenant; format (export only) to csv.
    public sealed class ConsoleSubscriberQuery
    {
        public string? Type { get; set; }
        public string? Status { get; set; }
        public string? Module { get; set; }
        public string? Plan { get; set; }
        public int? ExpiringWithinDays { get; set; }
        public bool? Overdue { get; set; }
        public int? InactiveDays { get; set; }
        public bool? AtRisk { get; set; }
        public string? Search { get; set; }
        public string? Sort { get; set; }
        public string? Format { get; set; }
        public int? PageNumber { get; set; }
        public int? PageSize { get; set; }

        public SubscriberType SubscriberTypeOrDefault()
            => !string.IsNullOrWhiteSpace(Type) && Enum.TryParse<SubscriberType>(Type, ignoreCase: true, out var type) ? type : SubscriberType.Tenant;

        public TabularFormat FormatOrDefault()
            => TabularFormats.TryParse(Format, out var format) ? format : TabularFormat.Csv;
    }

    public sealed record SubscriberModuleState(string Module, string State, DateTimeOffset? PaidThroughUtc);

    // One row shape for every subscriber type: tenant fields are null for consultants and the other way round. Contact
    // fields are the tenant's primary business contact, or the consultant's own account.
    public sealed record SubscriberRow(
        string Type,
        Guid Id,
        string Name,
        string Status,
        bool IsActive,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset? ExpiresAtUtc,
        DateTimeOffset? LastActivityAtUtc,
        int? DaysSinceLastActivity,
        string? ContactName,
        string? ContactEmail,
        string? ContactPhone,
        string? TenantType,
        string? Plan,
        IReadOnlyList<SubscriberModuleState>? Modules,
        DateTimeOffset? LastPaymentAtUtc,
        decimal? LastPaymentAmount,
        string? Currency,
        TenantHealth? Health,
        string? Specialization,
        string? VerificationStatus,
        bool? IsAvailableForRequests,
        Guid? AffiliatedTenantId,
        string? AffiliatedTenantName,
        int? ConsultationsCompletedLast30Days,
        decimal? CommissionPercent = null,
        string? StatusReason = null);

    public sealed record TenantSubscriberSummary(
        int Total,
        int Active,
        int Pending,
        int Suspended,
        int Expired,
        int AtRisk,
        int WithOverdueModules,
        int RenewalDue,
        int Inactive);

    public sealed record PharmacySubscriberSummary(int Total);

    public sealed record RevenueHeadline(string Currency, decimal ThisMonth, decimal PreviousMonth, decimal ExpectedMonthlyIncome);

    public sealed record ConsoleSummaryResponse(
        DateTimeOffset GeneratedAtUtc,
        TenantSubscriberSummary Tenants,
        ConsultantSubscriptionMetrics Consultants,
        PharmacySubscriberSummary Pharmacies,
        RevenueHeadline Revenue,
        ChurnMonthRow PreviousMonthChurn,
        ConsultantPayoutSummary ConsultantPayouts);

    // WithoutCommissionRate: consultant accounts that cannot be paid through the app until a rate is set. Failed payouts
    // count the last 30 days; manual review counts all payouts waiting for a decision.
    public sealed record ConsultantPayoutSummary(
        string Currency,
        int WithoutCommissionRate,
        decimal CommissionThisMonth,
        decimal PendingBalances,
        decimal AvailableBalances,
        int FailedPayoutsLast30Days,
        int PayoutsInManualReview);

    public sealed record TenantConsoleProfile(
        Guid Id,
        string Name,
        string TenantType,
        bool IsActive,
        DateTimeOffset CreatedAtUtc,
        string Status,
        string Plan,
        DateTimeOffset? ExpiresAtUtc,
        DateTimeOffset? LastPaymentAtUtc,
        decimal? LastPaymentAmount,
        string Currency,
        DateTimeOffset? LastActivityAtUtc);

    public sealed record StaffRoleCount(string Role, int Active, int Inactive);

    public sealed record MonthlyUsage(
        string Month,
        int PeakActiveStaffUsers,
        int SignIns,
        int BookingsCreated,
        int VisitsCompleted,
        int ConsultationsCompleted,
        long StorageBytes,
        int DaysRecorded);

    public sealed record TenantContactResponse(
        Guid Id,
        Guid TenantId,
        string Name,
        string? Title,
        string? Phone,
        string? Email,
        bool IsPrimary,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc);

    public sealed record TenantContactRequest(
        string Name,
        string? Title = null,
        string? Phone = null,
        string? Email = null,
        bool IsPrimary = false,
        string? Reason = null);

    public sealed record SubscriberNoteResponse(
        Guid Id,
        string SubscriberType,
        Guid SubscriberId,
        Guid AuthorUserId,
        string? AuthorName,
        string Body,
        DateTimeOffset CreatedAtUtc);

    public sealed record AddSubscriberNoteRequest(string Body);

    public sealed record TenantConsoleDetailResponse(
        TenantConsoleProfile Profile,
        IReadOnlyList<TenantContactResponse> Contacts,
        IReadOnlyList<BranchInfo> Branches,
        IReadOnlyList<StaffRoleCount> StaffCounts,
        BillingEndpoints.TenantSubscriptionResponse Subscription,
        PagedResult<BillingEndpoints.SubscriptionPaymentResponse> Payments,
        IReadOnlyList<MonthlyUsage> Usage,
        TenantHealth Health,
        IReadOnlyList<SubscriberNoteResponse> Notes,
        int NotesTotal);

    public sealed record ChurnMonthRow(
        string Month,
        DateTimeOffset MonthStartUtc,
        int SubscribedAtStart,
        int Churned,
        decimal? LogoChurnRatePercent,
        decimal MonthlyIncomeAtStart,
        decimal ChurnedMonthlyIncome,
        decimal? RevenueChurnRatePercent,
        bool IsFinal);

    public sealed record ChurnReportResponse(
        DateTimeOffset FromUtc,
        DateTimeOffset ToUtc,
        int ChurnAfterDays,
        string Currency,
        int TotalChurned,
        decimal TotalChurnedMonthlyIncome,
        IReadOnlyList<ChurnMonthRow> Months);
}
