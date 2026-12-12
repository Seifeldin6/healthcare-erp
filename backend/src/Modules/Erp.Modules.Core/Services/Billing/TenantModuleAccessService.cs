using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Billing;

// Per-instance cache of subscription snapshots and plan limits. Changes evict on the instance that made them; other API
// instances see them after at most Billing:AccessCacheSeconds. Access is computed from the snapshot at read time, so a
// paid period or grace period ending needs no eviction.
public sealed class BillingCache
{
    private readonly IMemoryCache _cache;
    private long _planVersion;
    private long _enabledVersion;

    public BillingCache(IMemoryCache cache)
    {
        _cache = cache;
    }

    internal IMemoryCache Store => _cache;

    internal string AccessKey(Guid tenantId) => $"billing:access:{tenantId}";

    internal string LimitsKey(Guid tenantId) => $"billing:limits:{tenantId}:{Interlocked.Read(ref _planVersion)}";

    internal string EnabledKey(string module) => $"billing:enabled:{module}:{Interlocked.Read(ref _enabledVersion)}";

    public void EvictTenant(Guid tenantId)
    {
        _cache.Remove(AccessKey(tenantId));
        _cache.Remove(LimitsKey(tenantId));
        Interlocked.Increment(ref _enabledVersion);
    }

    public void EvictPlans() => Interlocked.Increment(ref _planVersion);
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

public sealed class TenantPlanLimitsReader : ITenantPlanLimitsReader
{
    private readonly CoreDbContext _db;
    private readonly BillingCache _cache;
    private readonly MediaOptions _media;
    private readonly BillingOptions _options;

    public TenantPlanLimitsReader(CoreDbContext db, BillingCache cache, IOptions<MediaOptions> media, IOptions<BillingOptions> options)
    {
        _db = db;
        _cache = cache;
        _media = media.Value;
        _options = options.Value;
    }

    public async Task<StorageLimits> GetStorageLimitsAsync(StoragePartition partition, CancellationToken ct)
    {
        var defaults = new StorageLimits(_media.PartitionQuotaBytes, _media.UploadRequestsPerMinutePerPartition, _media.UploadRequestsPerMinutePerUser);
        if (partition.Kind != StoragePartitionKind.Tenant)
            return defaults;

        var plan = await _cache.Store.GetOrCreateAsync(_cache.LimitsKey(partition.Id), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(Math.Max(1, _options.AccessCacheSeconds));
            return await (
                    from s in _db.TenantSubscriptions.AsNoTracking()
                    join p in _db.TenantPlans.AsNoTracking() on s.PlanId equals p.Id
                    where s.TenantId == partition.Id
                    select new { p.StorageQuotaBytes, p.UploadsPerMinutePerTenant, p.UploadsPerMinutePerUser })
                .FirstOrDefaultAsync(ct);
        });

        return plan is null
            ? defaults
            : new StorageLimits(
                plan.StorageQuotaBytes ?? defaults.QuotaBytes,
                plan.UploadsPerMinutePerTenant ?? defaults.UploadsPerMinutePerPartition,
                plan.UploadsPerMinutePerUser ?? defaults.UploadsPerMinutePerUser);
    }
}
