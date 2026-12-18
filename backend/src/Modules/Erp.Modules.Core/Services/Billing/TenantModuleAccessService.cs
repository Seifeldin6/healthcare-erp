using System.Collections.Concurrent;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Billing;

// A billing change to apply on every API instance: one tenant's subscription (TenantId) or the plans (Plans).
public sealed record BillingCacheEviction(Guid? TenantId, bool Plans);

// Carries billing cache evictions to the other API instances. A single instance needs nothing (the default); with
// Cache:Provider=Redis the API registers a Redis pub/sub bus. A lost message only delays the change until the entry
// expires (Billing:AccessCacheSeconds).
public interface IBillingCacheEvictionBus
{
    void Publish(BillingCacheEviction eviction);
}

public sealed class LocalBillingCacheEvictionBus : IBillingCacheEvictionBus
{
    public void Publish(BillingCacheEviction eviction)
    {
    }
}

// Per-instance cache of subscription snapshots and plan limits. A change evicts on the instance that made it and is
// published to the others; entries also expire after Billing:AccessCacheSeconds. Access is computed from the snapshot at
// read time, so a paid period or grace period ending needs no eviction. Evictions bump a version that is part of every
// key, so a load that started before the change can only fill a key nobody reads any more. A tenant's change bumps only
// that tenant's version (its access and limits) and the module-wide enabled lists, never other tenants' entries.
public sealed class BillingCache
{
    private readonly IMemoryCache _cache;
    private readonly IBillingCacheEvictionBus _bus;
    private readonly ConcurrentDictionary<Guid, long> _tenantVersions = new();
    private long _enabledVersion;
    private long _planVersion;

    public BillingCache(IMemoryCache cache, IBillingCacheEvictionBus bus)
    {
        _cache = cache;
        _bus = bus;
    }

    internal IMemoryCache Store => _cache;

    internal string AccessKey(Guid tenantId) => $"billing:access:{tenantId}:{TenantVersion(tenantId)}";

    internal string LimitsKey(Guid tenantId) => $"billing:limits:{tenantId}:{TenantVersion(tenantId)}:{Interlocked.Read(ref _planVersion)}";

    internal string EnabledKey(string module) => $"billing:enabled:{module}:{Interlocked.Read(ref _enabledVersion)}";

    public void EvictTenant(Guid tenantId) => EvictAndPublish(new BillingCacheEviction(tenantId, Plans: false));

    public void EvictPlans() => EvictAndPublish(new BillingCacheEviction(null, Plans: true));

    // An eviction made by another instance; applied here only, never published again.
    public void Apply(BillingCacheEviction eviction)
    {
        if (eviction.TenantId is { } tenantId)
        {
            _tenantVersions.AddOrUpdate(tenantId, 1, (_, version) => version + 1);
            Interlocked.Increment(ref _enabledVersion);
        }

        if (eviction.Plans)
            Interlocked.Increment(ref _planVersion);
    }

    private long TenantVersion(Guid tenantId) => _tenantVersions.TryGetValue(tenantId, out var version) ? version : 0;

    private void EvictAndPublish(BillingCacheEviction eviction)
    {
        Apply(eviction);
        _bus.Publish(eviction);
    }
}

internal sealed record ModuleAccessRow(string ModuleName, SubscriptionModuleState State, DateTimeOffset? PaidThroughUtc, bool IsLegacyOpenEnded);

public sealed class TenantModuleAccessService : ITenantModuleAccess
{
    private readonly CoreDbContext _db;
    private readonly BillingCache _cache;
    private readonly BillingOptions _options;

    public TenantModuleAccessService(CoreDbContext db, BillingCache cache, IOptions<BillingOptions> options)
    {
        _db = db;
        _cache = cache;
        _options = options.Value;
    }

    public async Task<ModuleAccess> GetAccessAsync(Guid tenantId, string module, CancellationToken ct)
    {
        var rows = await _cache.Store.GetOrCreateAsync(_cache.AccessKey(tenantId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(Math.Max(1, _options.AccessCacheSeconds));
            return await _db.TenantSubscriptionModules.AsNoTracking()
                .Where(m => _db.TenantSubscriptions.Any(s => s.Id == m.TenantSubscriptionId && s.TenantId == tenantId))
                .Select(m => new ModuleAccessRow(m.ModuleName, m.State, m.PaidThroughUtc, m.IsLegacyOpenEnded))
                .ToListAsync(ct);
        }) ?? [];

        var row = rows.FirstOrDefault(r => string.Equals(r.ModuleName, module, StringComparison.OrdinalIgnoreCase));
        return row is null ? ModuleAccess.NotEnabled : AccessOf(row, DateTimeOffset.UtcNow, _options.GraceDays);
    }

    public async Task<IReadOnlyCollection<Guid>> GetEnabledTenantIdsAsync(string module, CancellationToken ct)
    {
        return await _cache.Store.GetOrCreateAsync(_cache.EnabledKey(module), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(Math.Max(1, _options.AccessCacheSeconds));
            var endOfGrace = DateTimeOffset.UtcNow.AddDays(-_options.GraceDays);
            return await (
                    from m in _db.TenantSubscriptionModules.AsNoTracking()
                    join s in _db.TenantSubscriptions.AsNoTracking() on m.TenantSubscriptionId equals s.Id
                    join t in _db.Tenants.AsNoTracking() on s.TenantId equals t.Id
                    where m.ModuleName == module &&
                          t.IsActive &&
                          (m.State == SubscriptionModuleState.Active || m.State == SubscriptionModuleState.PastDue) &&
                          ((m.PaidThroughUtc == null && m.IsLegacyOpenEnded) || m.PaidThroughUtc > endOfGrace)
                    select s.TenantId)
                .ToListAsync(ct);
        }) ?? [];
    }

    private static ModuleAccess AccessOf(ModuleAccessRow row, DateTimeOffset now, int graceDays)
    {
        if (row.State is not (SubscriptionModuleState.Active or SubscriptionModuleState.PastDue))
            return ModuleAccess.ReadOnly;
        if (row.PaidThroughUtc is not { } paidThrough)
            return row.IsLegacyOpenEnded ? ModuleAccess.Enabled : ModuleAccess.ReadOnly;
        return now < paidThrough.AddDays(graceDays) ? ModuleAccess.Enabled : ModuleAccess.ReadOnly;
    }
}

internal sealed record PlanLimitsRow(long? StorageQuotaBytes, int? UploadsPerMinutePerTenant, int? UploadsPerMinutePerUser, int? ApiRequestsPerMinute);

public sealed class TenantPlanLimitsReader : ITenantPlanLimitsReader
{
    private readonly CoreDbContext _db;
    private readonly BillingCache _cache;
    private readonly MediaOptions _media;
    private readonly BillingOptions _options;
    private readonly ApiRateLimitOptions _rateLimits;

    public TenantPlanLimitsReader(
        CoreDbContext db,
        BillingCache cache,
        IOptions<MediaOptions> media,
        IOptions<BillingOptions> options,
        IOptions<ApiRateLimitOptions> rateLimits)
    {
        _db = db;
        _cache = cache;
        _media = media.Value;
        _options = options.Value;
        _rateLimits = rateLimits.Value;
    }

    public async Task<StorageLimits> GetStorageLimitsAsync(StoragePartition partition, CancellationToken ct)
    {
        var defaults = new StorageLimits(_media.PartitionQuotaBytes, _media.UploadRequestsPerMinutePerPartition, _media.UploadRequestsPerMinutePerUser);
        if (partition.Kind != StoragePartitionKind.Tenant)
            return defaults;

        var plan = await PlanOfAsync(partition.Id, ct);
        return plan is null
            ? defaults
            : new StorageLimits(
                plan.StorageQuotaBytes ?? defaults.QuotaBytes,
                plan.UploadsPerMinutePerTenant ?? defaults.UploadsPerMinutePerPartition,
                plan.UploadsPerMinutePerUser ?? defaults.UploadsPerMinutePerUser);
    }

    public async Task<int> GetApiRequestsPerMinuteAsync(Guid tenantId, CancellationToken ct)
        => (await PlanOfAsync(tenantId, ct))?.ApiRequestsPerMinute ?? Math.Max(1, _rateLimits.TenantRequestsPerMinute);

    private Task<PlanLimitsRow?> PlanOfAsync(Guid tenantId, CancellationToken ct)
        => _cache.Store.GetOrCreateAsync(_cache.LimitsKey(tenantId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(Math.Max(1, _options.AccessCacheSeconds));
            return await (
                    from s in _db.TenantSubscriptions.AsNoTracking()
                    join p in _db.TenantPlans.AsNoTracking() on s.PlanId equals p.Id
                    where s.TenantId == tenantId
                    select new PlanLimitsRow(p.StorageQuotaBytes, p.UploadsPerMinutePerTenant, p.UploadsPerMinutePerUser, p.ApiRequestsPerMinute))
                .FirstOrDefaultAsync(ct);
        });
}
