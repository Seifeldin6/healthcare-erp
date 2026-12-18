using System.Collections.Concurrent;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.SharedKernel.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Erp.Modules.Accounting.Services;

public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    // Current-price lookups are cached per API instance for this long; the instance that changes a price list evicts its
    // own entries at once, other instances see the change within this time. 0 turns the cache off.
    public int PriceCacheSeconds { get; set; } = 60;
}

// Per-instance cache of current-price lookups, evicted per tenant. A lookup takes the tenant's token before it reads the
// database, so a price change committed during the read expires the entry it is about to store.
public sealed class PriceCache
{
    private readonly IMemoryCache _cache;
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _tokens = new();

    public PriceCache(IMemoryCache cache)
    {
        _cache = cache;
    }

    public CancellationToken TokenFor(Guid tenantId) => _tokens.GetOrAdd(tenantId, _ => new CancellationTokenSource()).Token;

    public bool TryGet(string key, out PriceQuote? quote)
    {
        if (_cache.TryGetValue(key, out CachedQuote? cached) && cached is not null)
        {
            quote = cached.Quote;
            return true;
        }

        quote = null;
        return false;
    }

    public void Set(string key, PriceQuote? quote, CancellationToken tenantToken, TimeSpan ttl)
    {
        if (tenantToken.IsCancellationRequested)
            return;
        using var entry = _cache.CreateEntry(key);
        entry.Value = new CachedQuote(quote);
        entry.AbsoluteExpirationRelativeToNow = ttl;
        entry.AddExpirationToken(new CancellationChangeToken(tenantToken));
    }

    public void Evict(Guid tenantId)
    {
        if (_tokens.TryRemove(tenantId, out var source))
        {
            source.Cancel();
            source.Dispose();
        }
    }

    private sealed record CachedQuote(PriceQuote? Quote);
}

public sealed class PriceListReader : IPriceListReader
{
    private readonly AccountingDbContext _db;
    private readonly PriceCache _cache;
    private readonly BillingOptions _options;

    public PriceListReader(AccountingDbContext db, PriceCache cache, IOptions<BillingOptions> options)
    {
        _db = db;
        _cache = cache;
        _options = options.Value;
    }

    public async Task<PriceQuote?> GetPriceAsync(PriceQuery query, CancellationToken ct = default)
    {
        var cacheable = query.AtUtc is null && _options.PriceCacheSeconds > 0;
        var key = $"price:{query.TenantId:N}:{query.BranchId:N}:{query.ServiceType}:{query.Code?.Trim().ToUpperInvariant()}:{query.DoctorUserId:N}:{query.DepartmentId:N}:{query.PayerId:N}";
        if (cacheable && _cache.TryGet(key, out var cached))
            return cached;

        var token = _cache.TokenFor(query.TenantId);
        var quote = await ResolveAsync(query, ct);
        if (cacheable)
            _cache.Set(key, quote, token, TimeSpan.FromSeconds(_options.PriceCacheSeconds));
        return quote;
    }

    public async Task<IReadOnlyList<PriceQuote?>> GetPricesAsync(IReadOnlyList<PriceQuery> queries, CancellationToken ct = default)
    {
        var quotes = new List<PriceQuote?>(queries.Count);
        foreach (var query in queries)
            quotes.Add(await GetPriceAsync(query, ct));
        return quotes;
    }

    public Task<bool> PayerExistsAsync(Guid tenantId, Guid payerId, CancellationToken ct = default)
        => _db.Payers.AsNoTracking().AnyAsync(p => p.Id == payerId && p.TenantId == tenantId && p.IsActive && !p.IsDeleted, ct);

    private async Task<PriceQuote?> ResolveAsync(PriceQuery query, CancellationToken ct)
    {
        var at = query.AtUtc ?? DateTimeOffset.UtcNow;
        var tenantId = query.TenantId;
        var branchId = query.BranchId;
        var payerId = query.PayerId;
        var code = string.IsNullOrWhiteSpace(query.Code) ? null : BillableService.NormalizeCode(query.Code);
        var doctorId = query.DoctorUserId;
        var departmentId = query.DepartmentId;
        var serviceType = query.ServiceType;

        var lists = _db.PriceLists.AsNoTracking()
            .Where(l => l.TenantId == tenantId &&
                        l.IsDefault &&
                        l.Status == PriceListStatus.Active &&
                        !l.IsDeleted &&
                        (l.BranchId == null || l.BranchId == branchId) &&
                        (l.Kind == PriceListKind.SelfPay || (payerId != null && l.Kind == PriceListKind.Payer && l.PayerId == payerId)));

        var services = _db.BillableServices.AsNoTracking()
            .Where(s => s.TenantId == tenantId &&
                        s.IsActive &&
                        !s.IsDeleted &&
                        s.ServiceType == serviceType &&
                        (code != null
                            ? s.Code == code
                            : (s.DoctorUserId == null || s.DoctorUserId == doctorId) && (s.DepartmentId == null || s.DepartmentId == departmentId)));

        var candidates = await _db.PriceListItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.ValidFromUtc <= at && (i.ValidToUtc == null || i.ValidToUtc > at))
            .Join(lists, i => i.PriceListId, l => l.Id, (i, l) => new { Item = i, List = l })
            .Join(services, x => x.Item.BillableServiceId, s => s.Id, (x, s) => new
            {
                ItemId = x.Item.Id,
                x.Item.UnitPrice,
                ListId = x.List.Id,
                x.List.Kind,
                x.List.BranchId,
                x.List.PayerId,
                x.List.Currency,
                ServiceId = s.Id,
                s.ServiceType,
                s.Code,
                s.Name,
                s.Unit,
                s.DoctorUserId,
                s.DepartmentId
            })
            .ToListAsync(ct);

        // The first list in resolution order that has a fitting item wins; inside it the most specific item wins.
        var best = candidates
            .OrderBy(c => (c.Kind == PriceListKind.Payer ? 0 : 2) + (c.BranchId is null ? 1 : 0))
            .ThenByDescending(c => (c.DoctorUserId is null ? 0 : 2) + (c.DepartmentId is null ? 0 : 1))
            .ThenBy(c => c.Code, StringComparer.Ordinal)
            .FirstOrDefault();

        return best is null
            ? null
            : new PriceQuote(
                best.ItemId,
                best.ListId,
                best.ServiceId,
                best.ServiceType,
                best.Code,
                best.Name,
                best.Unit.ToString(),
                best.UnitPrice,
                best.Currency,
                best.Kind == PriceListKind.Payer,
                best.PayerId);
    }
}
