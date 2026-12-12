using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Modules.Core.Services;

public enum SessionState
{
    Valid,
    Revoked,
    TenantDeactivated
}

// Checked on every authenticated request and hub invocation. State is cached briefly in the distributed cache (Redis
// when several instances run); the endpoints that deactivate users or tenants evict the entry, so revocation applies
// to the next request on every instance.
public sealed class SessionValidator
{
    private const int DefaultCacheSeconds = 30;

    private readonly IDistributedCache _cache;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly HubConnectionRegistry _hubConnections;
    private readonly TimeSpan _ttl;

    public SessionValidator(IDistributedCache cache, IServiceScopeFactory scopeFactory, HubConnectionRegistry hubConnections, IConfiguration configuration)
    {
        _cache = cache;
        _scopeFactory = scopeFactory;
        _hubConnections = hubConnections;
        _ttl = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue<int?>("Auth:SessionCacheSeconds") ?? DefaultCacheSeconds, 0, 300));
    }

    // Exists is false for a deleted or unknown user/tenant, so a negative answer is cached too.
    private sealed record UserSession(bool Exists, string SecurityStamp, bool IsActive, Guid? TenantId);

    private sealed record TenantSession(bool IsActive);

    // A session that does not exist or belongs to another user is closed for every purpose.
    private sealed record OpenSession(Guid UserId, bool IsOpen);

    // How often the last-seen time of an open session is written (at most), however many requests arrive.
    private static readonly TimeSpan LastSeenWriteInterval = TimeSpan.FromMinutes(5);

    // sessionId is the sid claim: tokens issued before sessions existed have none and are checked by the user state only.
    public async Task<SessionState> ValidateAsync(Guid userId, string? securityStamp, CancellationToken ct, Guid? sessionId = null)
    {
        if (string.IsNullOrEmpty(securityStamp))
            return SessionState.Revoked;

        var user = await GetOrLoadAsync(UserKey(userId), async db => await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserSession(true, u.SecurityStamp, u.IsActive, u.TenantId))
            .FirstOrDefaultAsync(ct) ?? new UserSession(false, string.Empty, false, null), ct);

        if (!user.Exists || !user.IsActive || !string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal))
            return SessionState.Revoked;

        if (sessionId is { } sid)
        {
            var session = await GetOrLoadAsync(SessionKey(sid), db => LoadSessionAsync(db, sid, ct), ct);
            if (!session.IsOpen || session.UserId != userId)
                return SessionState.Revoked;
        }

        if (user.TenantId is not { } tenantId)
            return SessionState.Valid;

        // Deleted tenants are hidden by the query filter and count as inactive. Subscription state is deliberately
        // not checked here: an expired or suspended subscription keeps login and read-only access.
        var tenant = await GetOrLoadAsync(TenantKey(tenantId), async db => new TenantSession(await db.Tenants
            .AsNoTracking()
            .AnyAsync(t => t.Id == tenantId && t.IsActive, ct)), ct);

        return tenant.IsActive ? SessionState.Valid : SessionState.TenantDeactivated;
    }

    private static async Task<OpenSession> LoadSessionAsync(CoreDbContext db, Guid sessionId, CancellationToken ct)
    {
        var session = await db.BranchSessions.AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => new { s.UserId, s.DeviceId, s.SignedOutAtUtc, s.LastSeenAtUtc })
            .FirstOrDefaultAsync(ct);
        if (session is null || session.SignedOutAtUtc is not null)
            return new OpenSession(session?.UserId ?? Guid.Empty, false);

        // The cache entry lives for seconds, so this runs at most once per entry, and only writes when the stored time is stale.
        var now = DateTimeOffset.UtcNow;
        if (now - session.LastSeenAtUtc >= LastSeenWriteInterval)
        {
            await db.BranchSessions
                .Where(s => s.Id == sessionId && s.SignedOutAtUtc == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.LastSeenAtUtc, now), ct);
            if (session.DeviceId is { } deviceId)
            {
                await db.RegisteredDevices
                    .Where(d => d.Id == deviceId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.LastSeenAtUtc, now), ct);
            }
        }

        return new OpenSession(session.UserId, true);
    }

    // Called after a session ended: the next request with its token is refused, and its hub connections close now.
    public async Task InvalidateSessionAsync(Guid sessionId, CancellationToken ct)
    {
        await _cache.RemoveAsync(SessionKey(sessionId), ct);
        await RevalidateHubConnectionsAsync(c => c.SessionId == sessionId, ct);
    }

    // Called after the change committed: the next request is re-checked, and open hub connections of the user are closed now.
    public async Task InvalidateUserAsync(Guid userId, CancellationToken ct)
    {
        await _cache.RemoveAsync(UserKey(userId), ct);

        // Every change that calls this (deactivation, role, tenant or password change, deletion) ends the user's tokens,
        // so their open sessions end too, for the sign-in history and the branch activity report.
        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var now = DateTimeOffset.UtcNow;
            var ended = await db.BranchSessions
                .Where(s => s.UserId == userId && s.SignedOutAtUtc == null)
                .Select(s => s.Id)
                .ToListAsync(ct);
            if (ended.Count > 0)
            {
                await db.BranchSessions
                    .Where(s => s.UserId == userId && s.SignedOutAtUtc == null)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(s => s.SignedOutAtUtc, now)
                        .SetProperty(s => s.EndReason, SessionEndReason.UserRevoked)
                        .SetProperty(s => s.UpdatedAt, now), ct);
                foreach (var sessionId in ended)
                    await _cache.RemoveAsync(SessionKey(sessionId), ct);
            }
        }

        await RevalidateHubConnectionsAsync(c => c.UserId == userId, ct);
    }

    public async Task InvalidateTenantAsync(Guid tenantId, CancellationToken ct)
    {
        await _cache.RemoveAsync(TenantKey(tenantId), ct);
        await RevalidateHubConnectionsAsync(null, ct);
    }

    // Aborts every open hub connection (of this instance) whose session is no longer valid; returns how many were closed.
    public async Task<int> RevalidateHubConnectionsAsync(Func<HubConnectionEntry, bool>? filter, CancellationToken ct)
    {
        var aborted = 0;
        foreach (var connection in _hubConnections.Snapshot(filter))
        {
            if (await ValidateAsync(connection.UserId, connection.SecurityStamp, ct, connection.SessionId) == SessionState.Valid)
                continue;

            connection.Abort();
            _hubConnections.Unregister(connection.ConnectionId);
            aborted++;
        }

        return aborted;
    }

    private async Task<T> GetOrLoadAsync<T>(string key, Func<CoreDbContext, Task<T>> load, CancellationToken ct)
    {
        var cached = await _cache.GetAsync(key, ct);
        if (cached is not null)
            return JsonSerializer.Deserialize<T>(cached)!;

        T value;
        using (var scope = _scopeFactory.CreateScope())
            value = await load(scope.ServiceProvider.GetRequiredService<CoreDbContext>());

        if (_ttl > TimeSpan.Zero)
            await _cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value), new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = _ttl }, ct);
        return value;
    }

    private static string UserKey(Guid userId) => $"session:user:{userId}";

    private static string SessionKey(Guid sessionId) => $"session:sid:{sessionId}";

    private static string TenantKey(Guid tenantId) => $"session:tenant:{tenantId}";
}
