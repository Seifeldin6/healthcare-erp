using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Exceptions;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Observability;
using Erp.SharedKernel.Reporting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Reporting;

public static class ReportScheduleCalendar
{
    // The first run strictly after `after`, at the local time of the schedule's day in the reporting time zone.
    public static DateTimeOffset Next(ReportFrequency frequency, TimeOnly localTime, int? dayOfWeek, int? dayOfMonth, DateTimeOffset after, TimeZoneInfo zone)
    {
        var start = ReportPeriods.LocalDate(after, zone);
        for (var offset = 0; offset <= 62; offset++)
        {
            var date = start.AddDays(offset);
            var matches = frequency switch
            {
                ReportFrequency.Daily => true,
                ReportFrequency.Weekly => (int)date.DayOfWeek == dayOfWeek,
                _ => date.Day == dayOfMonth
            };
            if (!matches)
                continue;

            var candidate = ReportPeriods.AtLocalTime(date, localTime, zone);
            if (candidate > after)
                return candidate;
        }

        throw new InvalidOperationException("No schedule occurrence within two months.");
    }
}

// Background work of the reporting engine: due schedules become one export per recipient (computed with that recipient's
// own access), queued exports are rendered into object storage, and expired files are deleted. Every step is safe to run
// on several API instances at once (row claims with SKIP LOCKED and leases).
public sealed class ReportJobRunner
{
    public const string ReportReadyType = "REPORT_READY";

    private readonly CoreDbContext _db;
    private readonly ReportEngine _engine;
    private readonly ReportFileRenderer _renderer;
    private readonly IFileStorageService _storage;
    private readonly NotificationDispatcher _notifications;
    private readonly ReportingOptions _options;
    private readonly ILogger<ReportJobRunner> _logger;

    public ReportJobRunner(
        CoreDbContext db,
        ReportEngine engine,
        ReportFileRenderer renderer,
        IFileStorageService storage,
        NotificationDispatcher notifications,
        IOptions<ReportingOptions> options,
        ILogger<ReportJobRunner> logger)
    {
        _db = db;
        _engine = engine;
        _renderer = renderer;
        _storage = storage;
        _notifications = notifications;
        _options = options.Value;
        _logger = logger;
    }

    // Each due schedule is claimed and run in its own transaction. One that fails is logged, skipped for the rest of this
    // pass and retried at the next one (it stays due); it never stops the other schedules.
    public async Task<int> RunDueSchedulesAsync(DateTimeOffset now, CancellationToken ct)
    {
        var failed = new List<Guid>();
        var ran = 0;
        for (var i = 0; i < Math.Max(1, _options.SchedulesPerPass); i++)
        {
            Guid? scheduleId = null;
            try
            {
                await using var transaction = await _db.Database.BeginTransactionAsync(ct);
                var excluded = failed.ToArray();
                var schedule = (await _db.ReportSchedules
                    .FromSql($"""
                        SELECT * FROM core.report_schedules
                        WHERE "IsActive" AND NOT "IsDeleted" AND "NextRunAtUtc" <= {now} AND NOT ("Id" = ANY({excluded}))
                        ORDER BY "NextRunAtUtc", "Id"
                        LIMIT 1
                        FOR UPDATE SKIP LOCKED
                        """)
                    .ToListAsync(ct)).FirstOrDefault();
                if (schedule is null)
                    break;

                scheduleId = schedule.Id;
                await RunScheduleAsync(schedule, now, ct);
                await _db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                ran++;
            }
            catch (Exception ex) when (scheduleId is { } id && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
            {
                _logger.LogError(ex, "Report schedule {ScheduleId} failed; it is retried at the next pass.", id);
                failed.Add(id);
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }

        return ran;
    }

    private async Task RunScheduleAsync(ReportSchedule schedule, DateTimeOffset now, CancellationToken ct)
    {
        var next = ReportScheduleCalendar.Next(schedule.Frequency, schedule.LocalTime, schedule.DayOfWeek, schedule.DayOfMonth, now, _options.Zone);
        var saved = await _db.SavedReports.FirstOrDefaultAsync(r => r.Id == schedule.SavedReportId && !r.IsDeleted, ct);
        if (saved is null)
        {
            schedule.Deactivate("SAVED_REPORT_NOT_FOUND", now);
            return;
        }

        var owner = await CallerAsync(schedule.OwnerUserId, ct);
        if (owner is null || owner.TenantId != schedule.TenantId)
        {
            schedule.Deactivate("FORBIDDEN", now);
            return;
        }

        try
        {
            await _engine.AuthorizeAsync(owner, saved.ReportKey, ct);
        }
        catch (DomainException ex) when (ex.Code is "FORBIDDEN" or "REPORT_NOT_FOUND")
        {
            schedule.Deactivate(ex.Code, now);
            return;
        }
        catch (DomainException ex)
        {
            _logger.LogInformation("Report schedule {ScheduleId} skipped this run ({Code}).", schedule.Id, ex.Code);
            schedule.MarkRun(now, next);
            return;
        }

        foreach (var recipientId in schedule.RecipientUserIds)
        {
            var recipient = await CallerAsync(recipientId, ct);
            if (recipient is null || recipient.TenantId != schedule.TenantId)
                continue;

            try
            {
                await _engine.AuthorizeAsync(recipient, saved.ReportKey, ct);
            }
            catch (DomainException)
            {
                continue;
            }

            _db.ReportExports.Add(ReportExport.Queue(
                recipient.UserId, recipient.TenantId, saved.ReportKey, saved.QueryJson, schedule.Format, schedule.Id, now,
                now.AddDays(Math.Max(1, _options.ExportRetentionDays))));
        }

        schedule.MarkRun(now, next);
    }

    public async Task<int> ProcessExportsAsync(int max, DateTimeOffset now, CancellationToken ct)
    {
        var processed = 0;
        for (var i = 0; i < max; i++)
        {
            var id = await ClaimNextExportAsync(now, ct);
            if (id is null)
                break;
            await ProcessExportAsync(id.Value, now, ct);
            processed++;
        }

        return processed;
    }

    // Fair across tenants: the next job comes from the tenant with the fewest exports running, oldest first.
    private async Task<Guid?> ClaimNextExportAsync(DateTimeOffset now, CancellationToken ct)
    {
        var lease = now.AddMinutes(Math.Max(1, _options.ExportLeaseMinutes));
        var claimed = await _db.Database.SqlQuery<Guid>($"""
            UPDATE core.report_exports e
            SET "Status" = 'Running', "Attempts" = e."Attempts" + 1, "LockedUntilUtc" = {lease}, "StartedAtUtc" = {now}, "UpdatedAt" = {now}
            WHERE e."Id" = (
                SELECT q."Id" FROM core.report_exports q
                WHERE NOT q."IsDeleted" AND q."ExpiresAtUtc" > {now}
                  AND (q."Status" = 'Queued' OR (q."Status" = 'Running' AND q."LockedUntilUtc" < {now}))
                ORDER BY (SELECT COUNT(*) FROM core.report_exports r
                          WHERE r."Status" = 'Running' AND r."LockedUntilUtc" >= {now}
                            AND r."TenantId" IS NOT DISTINCT FROM q."TenantId"),
                         q."CreatedAt"
                LIMIT 1
                FOR UPDATE SKIP LOCKED)
            RETURNING e."Id" AS "Value"
            """).ToListAsync(ct);
        return claimed.Count == 0 ? null : claimed[0];
    }

    public async Task ProcessExportAsync(Guid exportId, DateTimeOffset now, CancellationToken ct)
    {
        var export = await _db.ReportExports.FirstAsync(e => e.Id == exportId, ct);
        if (export.Status != ReportExportStatus.Running)
            return;

        if (export.Attempts > Math.Max(1, _options.MaxExportAttempts))
        {
            export.MarkFailed("INTERNAL_ERROR", now);
            await _db.SaveChangesAsync(ct);
            return;
        }

        try
        {
            var caller = await CallerAsync(export.RequestedByUserId, ct);
            if (caller is null || caller.TenantId != export.TenantId)
                throw new DomainException("FORBIDDEN", "The requester can no longer run this report.", 403);

            var definition = await _engine.AuthorizeAsync(caller, export.ReportKey, ct);
            var input = ReportJson.Deserialize(export.QueryJson);
            var query = _engine.Resolve(caller, definition, input, now);
            var maxRows = export.Format == ReportFormat.Pdf ? _options.MaxPdfRows : _options.MaxExportRows;
            var report = await _engine.RunAsync(caller, query, input, 1, 1, maxRows, ct);

            var organization = export.TenantId is { } tenantId
                ? await _db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Name).FirstOrDefaultAsync(ct) ?? "Tenant"
                : "Platform";
            var file = await _renderer.RenderAsync(report, export.Format, organization, export.Id.ToString("N")[..12].ToUpperInvariant(), ct);

            var objectKey = ObjectKey(export, file.Extension);
            using (var stream = new MemoryStream(file.Bytes))
                await _storage.WriteAsync(objectKey, stream, file.ContentType, ct);

            var fileName = $"{definition.Key.Replace('.', '-')}-{report.FromUtc:yyyyMMdd}-{report.ToUtc:yyyyMMdd}.{file.Extension}";
            export.MarkReady(objectKey, fileName, file.ContentType, file.Bytes.LongLength, report.Rows.TotalCount, now);
            _db.AuditLogs.Add(AuditLog.Create(
                export.RequestedByUserId,
                export.TenantId,
                definition.Module,
                nameof(ReportExport),
                export.Id.ToString(),
                AuditActionType.ExportReport,
                null,
                JsonSerializer.Serialize(new
                {
                    ReportKey = definition.Key,
                    Format = export.Format.ToString(),
                    Rows = report.Rows.TotalCount,
                    report.FromUtc,
                    report.ToUtc,
                    Dimensions = report.Dimensions.Select(d => d.Key),
                    export.ScheduleId
                }),
                null));
            await _db.SaveChangesAsync(ct);

            if (export.ScheduleId.HasValue)
            {
                await _notifications.DispatchAsync(
                    export.RequestedByUserId,
                    ReportReadyType,
                    "Your scheduled report is ready",
                    $"{definition.Title} is ready to download in Reports for the next {_options.ExportRetentionDays} days.",
                    JsonSerializer.Serialize(new { exportId = export.Id, reportKey = definition.Key }),
                    ct);
            }
        }
        catch (DomainException ex)
        {
            export.MarkFailed(ex.Code, now);
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Report export {ExportId} failed (attempt {Attempt}).", export.Id, export.Attempts);
            var code = ex is StorageUnavailableException ? "STORAGE_UNAVAILABLE" : "INTERNAL_ERROR";
            if (export.Attempts >= Math.Max(1, _options.MaxExportAttempts))
                export.MarkFailed(code, now);
            else
                export.Retry(code, now);
            await _db.SaveChangesAsync(ct);
        }
    }

    // Deletes expired files (the row stays as Expired, for the audit trail); a storage error leaves the row for the next pass.
    public async Task<int> PurgeExpiredAsync(DateTimeOffset now, CancellationToken ct)
    {
        var expired = await _db.ReportExports
            .Where(e => e.Status != ReportExportStatus.Expired && e.ExpiresAtUtc <= now)
            .OrderBy(e => e.ExpiresAtUtc)
            .Take(100)
            .ToListAsync(ct);

        var purged = 0;
        foreach (var export in expired)
        {
            if (export.ObjectKey is { } key)
            {
                try
                {
                    await _storage.DeleteAsync(key, ct);
                }
                catch (StorageUnavailableException)
                {
                    continue;
                }
            }

            export.Expire(now);
            purged++;
        }

        await _db.SaveChangesAsync(ct);
        return purged;
    }

    private static string ObjectKey(ReportExport export, string extension)
    {
        var partition = export.TenantId is { } tenantId
            ? StorageKeys.PartitionPrefix(StoragePartitionKind.Tenant, tenantId)
            : $"platform/{export.RequestedByUserId:N}";
        return $"reports/{partition}/{export.Id:N}.{extension}";
    }

    // The caller as the user is now: active, not deleted, current role and tenant (a role or tenant change takes effect).
    private async Task<ReportCaller?> CallerAsync(Guid userId, CancellationToken ct)
    {
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new { u.Id, u.Role, u.TenantId })
            .FirstOrDefaultAsync(ct);
        if (user is null)
            return null;

        if (user.TenantId is { } tenantId && !await _db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId && t.IsActive, ct))
            return null;

        return new ReportCaller(user.Id, user.Role.ToString(), user.TenantId);
    }
}

public sealed class ReportingBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ReportingOptions _options;
    private readonly ILogger<ReportingBackgroundService> _logger;

    public ReportingBackgroundService(IServiceScopeFactory scopeFactory, IOptions<ReportingOptions> options, ILogger<ReportingBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.BackgroundEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ErpTelemetry.RunJobAsync("reporting", async ct =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    var runner = scope.ServiceProvider.GetRequiredService<ReportJobRunner>();
                    var now = DateTimeOffset.UtcNow;
                    await runner.RunDueSchedulesAsync(now, ct);
                    await runner.ProcessExportsAsync(Math.Max(1, _options.ExportsPerPass), now, ct);
                    await runner.PurgeExpiredAsync(now, ct);
                }, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Reporting background pass failed.");
            }
        }
    }
}
