using System.Globalization;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Reporting;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Exceptions;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Reporting;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

// The reporting engine's API. Every report runs through ReportEngine, which re-checks the caller's role, tenant and module
// on every call (saved reports, exports and schedules included) and injects the scope itself.
public static class ReportEndpoints
{
    public const int MaxPendingExportsPerUser = 10;
    public static readonly IReadOnlyList<string> ShareableRoles = [Roles.TenantAdmin, Roles.Reception, Roles.Doctor, Roles.Nurse];

    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports").RequireAuthorization(Policies.ReportsRead);

        group.MapGet("/catalog", GetCatalog)
            .WithName("GetReportCatalog")
            .WithSummary("Reports the caller may run (by role and the tenant's modules), with their dimensions, measures, filters and limits.")
            .Produces<ReportCatalogResponse>(StatusCodes.Status200OK);

        group.MapPost("/{reportKey}/run", RunReport)
            .WithName("RunReport")
            .WithSummary("Runs a report: aggregated in the database, scoped to the caller, with optional period comparison. Clinical aggregates are audited.")
            .WithErrorCodes("REPORT_NOT_FOUND", "REPORT_QUERY_INVALID", "INVALID_DATE_RANGE", "MODULE_NOT_ENABLED")
            .Produces<ReportRunResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{reportKey}/drill-down", DrillDown)
            .WithName("DrillDownReport")
            .WithSummary("The records behind one group, paged; never patient identifiers or clinical fields. Clinical and research reports have no drill-down.")
            .WithErrorCodes("REPORT_NOT_FOUND", "REPORT_QUERY_INVALID", "INVALID_DATE_RANGE", "MODULE_NOT_ENABLED")
            .Produces<ReportDrillDownResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{reportKey}/exports", CreateExport)
            .WithName("CreateReportExport")
            .WithSummary("Queues a CSV, Excel or PDF export (202); poll GET /reports/exports/{exportId}. The file is audited when it is produced.")
            .WithErrorCodes("REPORT_NOT_FOUND", "REPORT_QUERY_INVALID", "INVALID_DATE_RANGE", "MODULE_NOT_ENABLED", "TOO_MANY_REQUESTS")
            .Produces<ReportExportResponse>(StatusCodes.Status202Accepted)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapGet("/exports", ListExports)
            .WithName("ListReportExports")
            .WithSummary("The caller's own exports (manual and scheduled), newest first.")
            .Produces<PagedResult<ReportExportResponse>>(StatusCodes.Status200OK);

        group.MapGet("/exports/{exportId:guid}", GetExport)
            .WithName("GetReportExport")
            .WithSummary("Status of one of the caller's exports.")
            .WithErrorCodes("REPORT_EXPORT_NOT_FOUND")
            .Produces<ReportExportResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/exports/{exportId:guid}/download", GetExportDownload)
            .WithName("GetReportExportDownload")
            .WithSummary("A short-lived signed download link for a ready export (requester only).")
            .WithErrorCodes("REPORT_EXPORT_NOT_FOUND", "REPORT_EXPORT_NOT_READY", "STORAGE_UNAVAILABLE")
            .Produces<ReportDownloadResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/saved", ListSavedReports)
            .WithName("ListSavedReports")
            .WithSummary("Saved reports the caller owns or that were shared with the caller's role in the caller's tenant.")
            .Produces<PagedResult<SavedReportResponse>>(StatusCodes.Status200OK);

        group.MapGet("/saved/{savedReportId:guid}", GetSavedReport)
            .WithName("GetSavedReport")
            .WithErrorCodes("SAVED_REPORT_NOT_FOUND")
            .Produces<SavedReportResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/saved", CreateSavedReport)
            .RequireLegalAcceptance()
            .WithName("CreateSavedReport")
            .WithSummary("Saves a report query; sharing names tenant roles. Access is re-checked on every run. Audited.")
            .WithErrorCodes("REPORT_NOT_FOUND", "REPORT_QUERY_INVALID", "INVALID_DATE_RANGE", "MODULE_NOT_ENABLED")
            .Produces<SavedReportResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPut("/saved/{savedReportId:guid}", UpdateSavedReport)
            .RequireLegalAcceptance()
            .WithName("UpdateSavedReport")
            .WithSummary("Changes the owner's saved report; audited.")
            .WithErrorCodes("SAVED_REPORT_NOT_FOUND", "REPORT_QUERY_INVALID", "INVALID_DATE_RANGE", "MODULE_NOT_ENABLED")
            .Produces<SavedReportResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapDelete("/saved/{savedReportId:guid}", DeleteSavedReport)
            .RequireLegalAcceptance()
            .WithName("DeleteSavedReport")
            .WithSummary("Deletes the owner's saved report and its schedules (soft delete); audited.")
            .WithErrorCodes("SAVED_REPORT_NOT_FOUND")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/schedules", ListSchedules)
            .WithName("ListReportSchedules")
            .WithSummary("The caller's report schedules.")
            .Produces<PagedResult<ReportScheduleResponse>>(StatusCodes.Status200OK);

        group.MapPost("/schedules", CreateSchedule)
            .RequireLegalAcceptance()
            .WithName("CreateReportSchedule")
            .WithSummary("Schedules a saved report with a relative period. Recipients are platform users who may run the report; each gets an export "
                         + "computed with their own access and a notification with no report content. Audited.")
            .WithErrorCodes("SAVED_REPORT_NOT_FOUND", "REPORT_QUERY_INVALID", "REPORT_RECIPIENT_NOT_ALLOWED", "REPORT_NOT_FOUND", "MODULE_NOT_ENABLED")
            .Produces<ReportScheduleResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPut("/schedules/{scheduleId:guid}", UpdateSchedule)
            .RequireLegalAcceptance()
            .WithName("UpdateReportSchedule")
            .WithSummary("Changes the owner's schedule (frequency, time, format, recipients, active); audited.")
            .WithErrorCodes("REPORT_SCHEDULE_NOT_FOUND", "SAVED_REPORT_NOT_FOUND", "REPORT_QUERY_INVALID", "REPORT_RECIPIENT_NOT_ALLOWED", "REPORT_NOT_FOUND", "MODULE_NOT_ENABLED")
            .Produces<ReportScheduleResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapDelete("/schedules/{scheduleId:guid}", DeleteSchedule)
            .RequireLegalAcceptance()
            .WithName("DeleteReportSchedule")
            .WithSummary("Deletes the owner's schedule (soft delete); audited.")
            .WithErrorCodes("REPORT_SCHEDULE_NOT_FOUND")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetCatalog(ICurrentUserService currentUser, ReportEngine engine, PaymentOptions payments, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var reports = await engine.CatalogAsync(caller, ct);
        return Results.Ok(new ReportCatalogResponse(
            engine.Options.TimeZone,
            payments.Currency,
            engine.Options.MinimumGroupSize,
            Enum.GetNames<RelativePeriod>(),
            reports.Select(d => new ReportDefinitionResponse(
                d.Key,
                d.Module,
                d.Title,
                d.Description,
                d.RoleScopes[caller.Role].ToString(),
                d.PrivacyClass.ToString(),
                d.Dimensions,
                d.Measures,
                d.Filters,
                d.DefaultGroupBy,
                d.DefaultMeasures,
                d.RequiredDimensions,
                d.MaxDimensions,
                d.MaxRangeDays,
                d.Alignment.ToString(),
                d.SupportsComparison,
                d.SupportsDrillDown && !d.IsSuppressed,
                d.DateBasis)).ToList()));
    }

    private static async Task<IResult> RunReport(string reportKey, RunReportRequest request, ICurrentUserService currentUser, ReportEngine engine, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var definition = await engine.AuthorizeAsync(caller, reportKey, ct);
        var input = request.ToQuery();
        var query = engine.Resolve(caller, definition, input, DateTimeOffset.UtcNow);
        return Results.Ok(await engine.RunAsync(caller, query, input, request.PageNumber ?? 1, request.PageSize ?? OptionalPaging.DefaultPageSize, null, ct));
    }

    private static async Task<IResult> DrillDown(string reportKey, DrillDownRequest request, ICurrentUserService currentUser, ReportEngine engine, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var definition = await engine.AuthorizeAsync(caller, reportKey, ct);
        var input = request.ToQuery();
        var query = engine.Resolve(caller, definition, input, DateTimeOffset.UtcNow);
        return Results.Ok(await engine.DrillDownAsync(query, request.GroupKeys, request.PageNumber ?? 1, request.PageSize ?? OptionalPaging.DefaultPageSize, ct));
    }

    private static async Task<IResult> CreateExport(
        string reportKey, CreateReportExportRequest request, ICurrentUserService currentUser, ReportEngine engine, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var definition = await engine.AuthorizeAsync(caller, reportKey, ct);
        var input = request.Query ?? new ReportQueryInput();
        var now = DateTimeOffset.UtcNow;
        engine.Resolve(caller, definition, input, now);

        var pending = await db.ReportExports.AsNoTracking()
            .CountAsync(e => e.RequestedByUserId == caller.UserId && (e.Status == ReportExportStatus.Queued || e.Status == ReportExportStatus.Running), ct);
        if (pending >= MaxPendingExportsPerUser)
            throw new DomainException("TOO_MANY_REQUESTS", $"At most {MaxPendingExportsPerUser} exports can wait at once; try again when one is ready.", 429);

        var export = ReportExport.Queue(
            caller.UserId, caller.TenantId, definition.Key, ReportJson.Serialize(input), request.Format, null, now,
            now.AddDays(Math.Max(1, engine.Options.ExportRetentionDays)));
        db.ReportExports.Add(export);
        await db.SaveChangesAsync(ct);

        return Results.Accepted($"/api/v1/reports/exports/{export.Id}", ToResponse(export));
    }

    private static async Task<IResult> ListExports([AsParameters] OptionalPaging paging, ICurrentUserService currentUser, CoreDbContext db, CancellationToken ct)
    {
        var userId = Caller(currentUser).UserId;
        var page = await db.ReportExports.AsNoTracking()
            .Where(e => e.RequestedByUserId == userId && !e.IsDeleted)
            .OrderByDescending(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Select(e => new ReportExportResponse(
                e.Id, e.ReportKey, e.Format.ToString(), e.Status.ToString(), e.RowCount, e.SizeBytes, e.FailureCode, e.ScheduleId,
                e.CreatedAt, e.CompletedAtUtc, e.ExpiresAtUtc))
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(page);
    }

    private static async Task<IResult> GetExport(Guid exportId, ICurrentUserService currentUser, CoreDbContext db, CancellationToken ct)
        => Results.Ok(ToResponse(await OwnExportAsync(db, exportId, Caller(currentUser).UserId, ct)));

    private static async Task<IResult> GetExportDownload(
        Guid exportId, ICurrentUserService currentUser, CoreDbContext db, IFileStorageService storage, ReportEngine engine, CancellationToken ct)
    {
        var export = await OwnExportAsync(db, exportId, Caller(currentUser).UserId, ct);
        if (export.Status != ReportExportStatus.Ready || export.ObjectKey is null || export.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            throw new DomainException("REPORT_EXPORT_NOT_READY", $"The export is {export.Status}; a download link exists only while it is Ready.", 409);

        PresignedRequest link;
        try
        {
            link = await storage.CreateDownloadUrlAsync(
                export.ObjectKey, export.ContentType ?? "application/octet-stream", export.FileName ?? $"report-{export.Id:N}", inline: false,
                TimeSpan.FromMinutes(Math.Clamp(engine.Options.DownloadLinkMinutes, 1, 60)), ct);
        }
        catch (StorageUnavailableException)
        {
            throw new DomainException("STORAGE_UNAVAILABLE", "File storage is temporarily unavailable; retry shortly.", 503);
        }

        return Results.Ok(new ReportDownloadResponse(link.Url, link.Method, link.ExpiresAtUtc, export.FileName, export.ContentType, export.SizeBytes));
    }

    private static async Task<IResult> ListSavedReports([AsParameters] OptionalPaging paging, ICurrentUserService currentUser, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var page = await VisibleSavedReports(db, caller)
            .OrderBy(r => r.Name)
            .ThenBy(r => r.Id)
            .Select(r => new { r.Id, r.OwnerUserId, r.ReportKey, r.Name, r.QueryJson, r.SharedWithRoles, r.CreatedAt, r.UpdatedAt })
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(PagedResult<SavedReportResponse>.Create(
            page.Items.Select(r => new SavedReportResponse(
                r.Id, r.ReportKey, r.Name, ReportJson.Deserialize(r.QueryJson), r.SharedWithRoles, r.OwnerUserId, r.OwnerUserId == caller.UserId, r.CreatedAt, r.UpdatedAt)).ToList(),
            page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> GetSavedReport(Guid savedReportId, ICurrentUserService currentUser, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var report = await VisibleSavedReports(db, caller).FirstOrDefaultAsync(r => r.Id == savedReportId, ct) ?? throw SavedReportNotFound();
        return Results.Ok(ToResponse(report, caller));
    }

    private static async Task<IResult> CreateSavedReport(
        SaveReportRequest request, ICurrentUserService currentUser, ReportEngine engine, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var definition = await engine.AuthorizeAsync(caller, request.ReportKey.Trim(), ct);
        engine.Resolve(caller, definition, request.Query, DateTimeOffset.UtcNow);
        var roles = ValidateSharing(caller, request.SharedWithRoles);

        var now = DateTimeOffset.UtcNow;
        var report = SavedReport.Create(caller.UserId, caller.TenantId, definition.Key, request.Name, ReportJson.Serialize(request.Query), roles, now);
        db.SavedReports.Add(report);
        db.AuditLogs.Add(AuditLog.Create(
            caller.UserId, caller.TenantId, ModuleNames.Core, nameof(SavedReport), report.Id.ToString(), AuditActionType.SaveReport,
            null, JsonSerializer.Serialize(new { report.ReportKey, report.Name, report.SharedWithRoles }), null));
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/v1/reports/saved/{report.Id}", ToResponse(report, caller));
    }

    private static async Task<IResult> UpdateSavedReport(
        Guid savedReportId, SaveReportRequest request, ICurrentUserService currentUser, ReportEngine engine, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var report = await db.SavedReports.FirstOrDefaultAsync(r => r.Id == savedReportId && r.OwnerUserId == caller.UserId && !r.IsDeleted, ct)
            ?? throw SavedReportNotFound();
        if (!string.Equals(report.ReportKey, request.ReportKey.Trim(), StringComparison.Ordinal))
            throw new DomainException("REPORT_QUERY_INVALID", "A saved report keeps its report; save a new one for another report.", 400);

        var definition = await engine.AuthorizeAsync(caller, report.ReportKey, ct);
        engine.Resolve(caller, definition, request.Query, DateTimeOffset.UtcNow);
        var roles = ValidateSharing(caller, request.SharedWithRoles);

        var oldJson = JsonSerializer.Serialize(new { report.Name, report.SharedWithRoles, report.QueryJson });
        report.Update(request.Name, ReportJson.Serialize(request.Query), roles, DateTimeOffset.UtcNow);
        db.AuditLogs.Add(AuditLog.Create(
            caller.UserId, caller.TenantId, ModuleNames.Core, nameof(SavedReport), report.Id.ToString(), AuditActionType.UpdateSavedReport,
            oldJson, JsonSerializer.Serialize(new { report.Name, report.SharedWithRoles, report.QueryJson }), null));
        await db.SaveChangesAsync(ct);

        return Results.Ok(ToResponse(report, caller));
    }

    private static async Task<IResult> DeleteSavedReport(Guid savedReportId, ICurrentUserService currentUser, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var report = await db.SavedReports.FirstOrDefaultAsync(r => r.Id == savedReportId && r.OwnerUserId == caller.UserId && !r.IsDeleted, ct)
            ?? throw SavedReportNotFound();

        report.SoftDelete(caller.UserId.ToString());
        var schedules = await db.ReportSchedules.Where(s => s.SavedReportId == report.Id && !s.IsDeleted).ToListAsync(ct);
        foreach (var schedule in schedules)
            schedule.SoftDelete(caller.UserId.ToString());
        db.AuditLogs.Add(AuditLog.Create(
            caller.UserId, caller.TenantId, ModuleNames.Core, nameof(SavedReport), report.Id.ToString(), AuditActionType.DeleteSavedReport,
            JsonSerializer.Serialize(new { report.ReportKey, report.Name, Schedules = schedules.Count }), null, null));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ListSchedules([AsParameters] OptionalPaging paging, ICurrentUserService currentUser, CoreDbContext db, ReportEngine engine, CancellationToken ct)
    {
        var userId = Caller(currentUser).UserId;
        var page = await db.ReportSchedules.AsNoTracking()
            .Where(s => s.OwnerUserId == userId && !s.IsDeleted)
            .OrderBy(s => s.NextRunAtUtc)
            .ThenBy(s => s.Id)
            .ToPagedResultAsync(paging, ct);
        return Results.Ok(PagedResult<ReportScheduleResponse>.Create(
            page.Items.Select(s => ToResponse(s, engine.Options.TimeZone)).ToList(), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> CreateSchedule(
        ReportScheduleRequest request, ICurrentUserService currentUser, ReportEngine engine, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var saved = await db.SavedReports.FirstOrDefaultAsync(r => r.Id == request.SavedReportId && r.OwnerUserId == caller.UserId && !r.IsDeleted, ct)
            ?? throw SavedReportNotFound();
        await ValidateScheduleAsync(caller, saved, request, engine, db, ct);

        var now = DateTimeOffset.UtcNow;
        var localTime = TimeOnly.ParseExact(request.LocalTime, "HH:mm", CultureInfo.InvariantCulture);
        var schedule = ReportSchedule.Create(
            saved.Id, caller.UserId, caller.TenantId, request.Frequency, localTime, request.DayOfWeek, request.DayOfMonth, request.Format,
            request.RecipientUserIds, ReportScheduleCalendar.Next(request.Frequency, localTime, request.DayOfWeek, request.DayOfMonth, now, engine.Options.Zone), now);
        db.ReportSchedules.Add(schedule);
        db.AuditLogs.Add(AuditLog.Create(
            caller.UserId, caller.TenantId, ModuleNames.Core, nameof(ReportSchedule), schedule.Id.ToString(), AuditActionType.CreateReportSchedule,
            null, JsonSerializer.Serialize(ToResponse(schedule, engine.Options.TimeZone)), null));
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/v1/reports/schedules/{schedule.Id}", ToResponse(schedule, engine.Options.TimeZone));
    }

    private static async Task<IResult> UpdateSchedule(
        Guid scheduleId, ReportScheduleRequest request, ICurrentUserService currentUser, ReportEngine engine, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var schedule = await db.ReportSchedules.FirstOrDefaultAsync(s => s.Id == scheduleId && s.OwnerUserId == caller.UserId && !s.IsDeleted, ct)
            ?? throw new DomainException("REPORT_SCHEDULE_NOT_FOUND", "The report schedule does not exist among your schedules.", 404);
        if (request.SavedReportId != schedule.SavedReportId)
            throw new DomainException("REPORT_QUERY_INVALID", "A schedule keeps its saved report; create a new schedule for another one.", 400);

        var saved = await db.SavedReports.FirstOrDefaultAsync(r => r.Id == schedule.SavedReportId && r.OwnerUserId == caller.UserId && !r.IsDeleted, ct)
            ?? throw SavedReportNotFound();
        await ValidateScheduleAsync(caller, saved, request, engine, db, ct);

        var now = DateTimeOffset.UtcNow;
        var oldJson = JsonSerializer.Serialize(ToResponse(schedule, engine.Options.TimeZone));
        var localTime = TimeOnly.ParseExact(request.LocalTime, "HH:mm", CultureInfo.InvariantCulture);
        schedule.Update(
            request.Frequency, localTime, request.DayOfWeek, request.DayOfMonth, request.Format, request.RecipientUserIds, request.IsActive ?? true,
            ReportScheduleCalendar.Next(request.Frequency, localTime, request.DayOfWeek, request.DayOfMonth, now, engine.Options.Zone), now);
        db.AuditLogs.Add(AuditLog.Create(
            caller.UserId, caller.TenantId, ModuleNames.Core, nameof(ReportSchedule), schedule.Id.ToString(), AuditActionType.UpdateReportSchedule,
            oldJson, JsonSerializer.Serialize(ToResponse(schedule, engine.Options.TimeZone)), null));
        await db.SaveChangesAsync(ct);

        return Results.Ok(ToResponse(schedule, engine.Options.TimeZone));
    }

    private static async Task<IResult> DeleteSchedule(Guid scheduleId, ICurrentUserService currentUser, CoreDbContext db, CancellationToken ct)
    {
        var caller = Caller(currentUser);
        var schedule = await db.ReportSchedules.FirstOrDefaultAsync(s => s.Id == scheduleId && s.OwnerUserId == caller.UserId && !s.IsDeleted, ct)
            ?? throw new DomainException("REPORT_SCHEDULE_NOT_FOUND", "The report schedule does not exist among your schedules.", 404);

        schedule.SoftDelete(caller.UserId.ToString());
        db.AuditLogs.Add(AuditLog.Create(
            caller.UserId, caller.TenantId, ModuleNames.Core, nameof(ReportSchedule), schedule.Id.ToString(), AuditActionType.DeleteReportSchedule,
            JsonSerializer.Serialize(new { schedule.SavedReportId, schedule.Frequency }), null, null));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // A schedule needs a rolling period, and every recipient must be an active user of the owner's tenant (or, for the
    // platform owner, another SuperAdmin) whose role may run the report. Access is checked again at every run.
    private static async Task ValidateScheduleAsync(
        ReportCaller caller, SavedReport saved, ReportScheduleRequest request, ReportEngine engine, CoreDbContext db, CancellationToken ct)
    {
        var definition = await engine.AuthorizeAsync(caller, saved.ReportKey, ct);
        if (ReportJson.Deserialize(saved.QueryJson).RelativePeriod is null)
            throw new DomainException("REPORT_QUERY_INVALID", "A scheduled report needs a saved query with a relativePeriod, so each run covers a new period.", 400);

        var ids = request.RecipientUserIds.Distinct().ToList();
        var recipients = await db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.IsActive)
            .Select(u => new { u.Id, u.Role, u.TenantId })
            .ToListAsync(ct);
        var allowed = recipients
            .Where(u => u.TenantId == caller.TenantId && definition.RoleScopes.ContainsKey(u.Role.ToString()))
            .Select(u => u.Id)
            .ToHashSet();
        if (ids.Any(id => !allowed.Contains(id)))
        {
            throw new DomainException(
                "REPORT_RECIPIENT_NOT_ALLOWED",
                "Every recipient must be an active user of your organization whose role may run this report.",
                400);
        }
    }

    private static IReadOnlyList<string> ValidateSharing(ReportCaller caller, IReadOnlyList<string>? roles)
    {
        var shared = (roles ?? []).Select(r => r.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (shared.Count > 0 && caller.TenantId is null)
            throw new DomainException("VALIDATION_ERROR", "Only tenant reports can be shared, and only with roles of the same tenant.", 400);
        return shared;
    }

    private static IQueryable<SavedReport> VisibleSavedReports(CoreDbContext db, ReportCaller caller)
        => db.SavedReports.AsNoTracking().Where(r => !r.IsDeleted &&
            (r.OwnerUserId == caller.UserId || (caller.TenantId != null && r.TenantId == caller.TenantId && r.SharedWithRoles.Contains(caller.Role))));

    private static async Task<ReportExport> OwnExportAsync(CoreDbContext db, Guid exportId, Guid userId, CancellationToken ct)
        => await db.ReportExports.AsNoTracking().FirstOrDefaultAsync(e => e.Id == exportId && e.RequestedByUserId == userId && !e.IsDeleted, ct)
           ?? throw new DomainException("REPORT_EXPORT_NOT_FOUND", "The export does not exist among your exports.", 404);

    private static ReportCaller Caller(ICurrentUserService currentUser)
        => new(
            currentUser.UserId ?? throw new DomainException("FORBIDDEN", "The caller is not identified.", 403),
            currentUser.Role ?? string.Empty,
            currentUser.TenantId is { } tenantId && tenantId != Guid.Empty ? tenantId : null);

    private static DomainException SavedReportNotFound()
        => new("SAVED_REPORT_NOT_FOUND", "The saved report does not exist or is not visible to you.", 404);

    private static ReportExportResponse ToResponse(ReportExport e)
        => new(e.Id, e.ReportKey, e.Format.ToString(), e.Status.ToString(), e.RowCount, e.SizeBytes, e.FailureCode, e.ScheduleId, e.CreatedAt, e.CompletedAtUtc, e.ExpiresAtUtc);

    private static SavedReportResponse ToResponse(SavedReport r, ReportCaller caller)
        => new(r.Id, r.ReportKey, r.Name, ReportJson.Deserialize(r.QueryJson), r.SharedWithRoles, r.OwnerUserId, r.OwnerUserId == caller.UserId, r.CreatedAt, r.UpdatedAt);

    private static ReportScheduleResponse ToResponse(ReportSchedule s, string timeZone)
        => new(
            s.Id, s.SavedReportId, s.Frequency.ToString(), s.LocalTime.ToString("HH:mm", CultureInfo.InvariantCulture), timeZone, s.DayOfWeek, s.DayOfMonth,
            s.Format.ToString(), s.RecipientUserIds, s.NextRunAtUtc, s.LastRunAtUtc, s.IsActive, s.DeactivationReason);

    public sealed record ReportDefinitionResponse(
        string Key,
        string Module,
        string Title,
        string Description,
        string Scope,
        string PrivacyClass,
        IReadOnlyList<ReportDimensionInfo> Dimensions,
        IReadOnlyList<ReportMeasureInfo> Measures,
        IReadOnlyList<ReportFilterInfo> Filters,
        IReadOnlyList<string> DefaultGroupBy,
        IReadOnlyList<string> DefaultMeasures,
        IReadOnlyList<string> RequiredDimensions,
        int MaxDimensions,
        int MaxRangeDays,
        string Alignment,
        bool SupportsComparison,
        bool SupportsDrillDown,
        string DateBasis);

    public sealed record ReportCatalogResponse(
        string TimeZone,
        string Currency,
        int MinimumGroupSize,
        IReadOnlyList<string> RelativePeriods,
        IReadOnlyList<ReportDefinitionResponse> Reports);

    public sealed record RunReportRequest(
        DateTimeOffset? From = null,
        DateTimeOffset? To = null,
        RelativePeriod? RelativePeriod = null,
        Dictionary<string, string>? Filters = null,
        List<string>? GroupBy = null,
        List<string>? Measures = null,
        ReportCompareTo? CompareTo = null,
        string? SortBy = null,
        bool? SortDescending = null,
        int? PageNumber = null,
        int? PageSize = null)
    {
        public ReportQueryInput ToQuery() => new()
        {
            From = From,
            To = To,
            RelativePeriod = RelativePeriod,
            Filters = Filters,
            GroupBy = GroupBy,
            Measures = Measures,
            CompareTo = CompareTo,
            SortBy = SortBy,
            SortDescending = SortDescending
        };
    }

    public sealed record DrillDownRequest(
        DateTimeOffset? From = null,
        DateTimeOffset? To = null,
        RelativePeriod? RelativePeriod = null,
        Dictionary<string, string>? Filters = null,
        List<string>? GroupBy = null,
        List<string?>? GroupKeys = null,
        int? PageNumber = null,
        int? PageSize = null)
    {
        public ReportQueryInput ToQuery() => new()
        {
            From = From,
            To = To,
            RelativePeriod = RelativePeriod,
            Filters = Filters,
            GroupBy = GroupBy
        };
    }

    public sealed record CreateReportExportRequest(ReportQueryInput? Query, ReportFormat Format);

    public sealed record ReportExportResponse(
        Guid Id,
        string ReportKey,
        string Format,
        string Status,
        int? RowCount,
        long? SizeBytes,
        string? FailureCode,
        Guid? ScheduleId,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset? CompletedAtUtc,
        DateTimeOffset ExpiresAtUtc);

    public sealed record ReportDownloadResponse(string Url, string Method, DateTimeOffset ExpiresAtUtc, string? FileName, string? ContentType, long? SizeBytes);

    public sealed record SaveReportRequest(string ReportKey, string Name, ReportQueryInput Query, IReadOnlyList<string>? SharedWithRoles = null);

    public sealed record SavedReportResponse(
        Guid Id,
        string ReportKey,
        string Name,
        ReportQueryInput Query,
        IReadOnlyList<string> SharedWithRoles,
        Guid OwnerUserId,
        bool IsOwner,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc);

    public sealed record ReportScheduleRequest(
        Guid SavedReportId,
        ReportFrequency Frequency,
        string LocalTime,
        ReportFormat Format,
        IReadOnlyList<Guid> RecipientUserIds,
        int? DayOfWeek = null,
        int? DayOfMonth = null,
        bool? IsActive = null);

    public sealed record ReportScheduleResponse(
        Guid Id,
        Guid SavedReportId,
        string Frequency,
        string LocalTime,
        string TimeZone,
        int? DayOfWeek,
        int? DayOfMonth,
        string Format,
        IReadOnlyList<Guid> RecipientUserIds,
        DateTimeOffset NextRunAtUtc,
        DateTimeOffset? LastRunAtUtc,
        bool IsActive,
        string? DeactivationReason);
}
