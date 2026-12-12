using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Billing;

// Moves modules whose paid period ended to PastDue, then to Expired after Billing:GraceDays, and sends the renewal
// reminders. One runner at a time across API instances (transaction-scoped advisory lock); a run that finds the lock
// taken does nothing.
public sealed class SubscriptionLifecycleRunner
{
    // "BILL" lifecycle lock.
    private const long LockKey = 0x42494C4C_0001;

    private readonly CoreDbContext _db;
    private readonly BillingCache _cache;
    private readonly IIntegrationEventDispatcher _events;
    private readonly BillingOptions _options;

    public SubscriptionLifecycleRunner(CoreDbContext db, BillingCache cache, IIntegrationEventDispatcher events, IOptions<BillingOptions> options)
    {
        _db = db;
        _cache = cache;
        _events = events;
        _options = options.Value;
    }

    public async Task<int> RunOnceAsync(DateTimeOffset now, CancellationToken ct)
    {
        var reminderDays = _options.EffectiveReminderDays();
        var horizon = now.AddDays(reminderDays.DefaultIfEmpty(0).Max());
        var changedTenants = new List<Guid>();
        using var collected = IntegrationEventCollector.BeginScope();

        await using (var transaction = await _db.Database.BeginTransactionAsync(ct))
        {
            var locked = await _db.Database
                .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockKey}) AS \"Value\"")
                .SingleAsync(ct);
            if (!locked)
                return 0;

            var candidates = await _db.TenantSubscriptionModules.AsNoTracking()
                .Where(m => (m.State == SubscriptionModuleState.Active || m.State == SubscriptionModuleState.PastDue) &&
                            m.PaidThroughUtc != null && m.PaidThroughUtc <= horizon)
                .Select(m => m.TenantSubscriptionId)
                .Distinct()
                .ToListAsync(ct);
            if (candidates.Count == 0)
                return 0;

            var subscriptions = await _db.TenantSubscriptions
                .Include(s => s.Modules)
                .Where(s => candidates.Contains(s.Id))
                .ToListAsync(ct);

            foreach (var subscription in subscriptions)
            {
                var changes = subscription.AdvanceLifecycle(now, _options.GraceDays, reminderDays);
                if (changes.Count == 0)
                    continue;

                changedTenants.Add(subscription.TenantId);
                foreach (var kind in changes.Where(c => c.Kind != TenantSubscription.RenewalDueKind).Select(c => c.Kind).Distinct())
                    _db.AddIntegrationEvent(new TenantModulesChangedIntegrationEvent(subscription.TenantId, kind, subscription.Snapshot(), null, now));

                foreach (var reminder in changes.Where(c => c.Kind == TenantSubscription.RenewalDueKind))
                {
                    _db.AddIntegrationEvent(new SubscriptionRenewalDueIntegrationEvent(
                        subscription.TenantId, reminder.Module, reminder.PaidThroughUtc!.Value, reminder.DaysBefore!.Value, now));
                }
            }

            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        foreach (var tenantId in changedTenants)
            _cache.EvictTenant(tenantId);
        await _events.FlushPendingAsync(ct);
        return changedTenants.Count;
    }
}

public sealed class SubscriptionLifecycleService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BillingOptions _options;
    private readonly ILogger<SubscriptionLifecycleService> _logger;

    public SubscriptionLifecycleService(IServiceScopeFactory scopeFactory, IOptions<BillingOptions> options, ILogger<SubscriptionLifecycleService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.LifecycleIntervalMinutes)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var changed = await ErpTelemetry.RunJobAsync("subscription-lifecycle", async ct =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    return await scope.ServiceProvider.GetRequiredService<SubscriptionLifecycleRunner>().RunOnceAsync(DateTimeOffset.UtcNow, ct);
                }, stoppingToken);
                if (changed > 0)
                    _logger.LogInformation("Subscription lifecycle updated {Count} tenants.", changed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Subscription lifecycle run failed.");
            }
        }
    }
}
