using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.OwnerConsole;

// Writes core.tenant_usage_daily: every module's ITenantUsageReader counts its own data (no cross-module query) and the
// shares are added per tenant. Each run computes the days after the last computed one, up to yesterday (UTC), and at most
// Console:UsageBackfillDays back. One writer at a time across API instances (transaction-scoped advisory lock).
public sealed class TenantUsageSnapshotRunner
{
    // "USAG" snapshot lock.
    private const long LockKey = 0x55534147_0001;

    private readonly CoreDbContext _db;
    private readonly IEnumerable<ITenantUsageReader> _readers;
    private readonly OwnerConsoleOptions _options;

    public TenantUsageSnapshotRunner(CoreDbContext db, IEnumerable<ITenantUsageReader> readers, IOptions<OwnerConsoleOptions> options)
    {
        _db = db;
        _readers = readers;
        _options = options.Value;
    }

    public async Task<int> RunOnceAsync(DateTimeOffset now, CancellationToken ct)
    {
        var yesterday = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-1);
        var earliest = yesterday.AddDays(1 - Math.Max(1, _options.UsageBackfillDays));
        var last = await _db.TenantUsageDaily.AsNoTracking().MaxAsync(u => (DateOnly?)u.UsageDate, ct);
        var start = last is { } l && l.AddDays(1) > earliest ? l.AddDays(1) : earliest;

        var computed = 0;
        for (var day = start; day <= yesterday; day = day.AddDays(1))
        {
            if (!await SnapshotDayAsync(day, now, ct))
                break;
            computed++;
        }

        return computed;
    }

    // Replaces the rows of one day with a row per existing tenant (zero rows included, so trends see quiet days).
    // Returns false when another instance holds the lock.
    public async Task<bool> SnapshotDayAsync(DateOnly date, DateTimeOffset now, CancellationToken ct)
    {
        var shares = new List<TenantUsageCounts>();
        foreach (var reader in _readers)
            shares.AddRange(await reader.GetDailyUsageAsync(date, ct));

        var totals = shares
            .GroupBy(s => s.TenantId)
            .ToDictionary(g => g.Key, g => new TenantUsageCounts(
                g.Key,
                g.Sum(s => s.ActiveStaffUsers),
                g.Sum(s => s.SignIns),
                g.Sum(s => s.BookingsCreated),
                g.Sum(s => s.VisitsCompleted),
                g.Sum(s => s.ConsultationsCompleted),
                g.Sum(s => s.StorageBytes)));

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var locked = await _db.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"")
            .SingleAsync(ct);
        if (!locked)
            return false;

        var tenantIds = await _db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct);
        await _db.TenantUsageDaily.Where(u => u.UsageDate == date).ExecuteDeleteAsync(ct);
        foreach (var tenantId in tenantIds)
        {
            var t = totals.GetValueOrDefault(tenantId) ?? new TenantUsageCounts(tenantId);
            _db.TenantUsageDaily.Add(TenantUsageDaily.Create(
                tenantId, date, t.ActiveStaffUsers, t.SignIns, t.BookingsCreated, t.VisitsCompleted, t.ConsultationsCompleted, t.StorageBytes, now));
        }

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}

public sealed class TenantUsageSnapshotService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OwnerConsoleOptions _options;
    private readonly ILogger<TenantUsageSnapshotService> _logger;

    public TenantUsageSnapshotService(IServiceScopeFactory scopeFactory, IOptions<OwnerConsoleOptions> options, ILogger<TenantUsageSnapshotService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.UsageSnapshotIntervalMinutes)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var days = await ErpTelemetry.RunJobAsync("tenant-usage-snapshot", async ct =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    return await scope.ServiceProvider.GetRequiredService<TenantUsageSnapshotRunner>().RunOnceAsync(DateTimeOffset.UtcNow, ct);
                }, stoppingToken);
                if (days > 0)
                    _logger.LogInformation("Tenant usage snapshot computed {Days} days.", days);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Tenant usage snapshot run failed.");
            }
        }
    }
}
