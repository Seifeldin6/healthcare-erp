using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;

namespace Erp.Modules.Core.Services;

// Per-identifier lockout on top of the per-IP rate limiter: repeated failures for one email or phone lock it for a
// window, whether or not the account exists, so the response never reveals which identifiers are registered. The
// counter lives in the distributed cache so all API instances share it; increments are read-modify-write, so under
// heavy parallel guessing a few extra attempts can slip through before the lock applies.
public sealed class LoginAttemptLimiter
{
    private readonly IDistributedCache _cache;
    private readonly IConfiguration _configuration;

    public LoginAttemptLimiter(IDistributedCache cache, IConfiguration configuration)
    {
        _cache = cache;
        _configuration = configuration;
    }

    private int MaxFailures => Math.Max(1, _configuration.GetValue<int?>("RateLimiting:LoginMaxFailures") ?? 5);

    private TimeSpan LockoutWindow => TimeSpan.FromMinutes(Math.Max(1, _configuration.GetValue<int?>("RateLimiting:LoginLockoutMinutes") ?? 15));

    private sealed record Attempts(int Failures, DateTimeOffset WindowEndsAtUtc);

    public async Task<TimeSpan?> GetLockoutRemainingAsync(string identifier, CancellationToken ct)
    {
        var attempts = await ReadAsync(identifier, ct);
        if (attempts is null)
            return null;

        var remaining = attempts.WindowEndsAtUtc - DateTimeOffset.UtcNow;
        return attempts.Failures >= MaxFailures && remaining > TimeSpan.Zero ? remaining : null;
    }

    public async Task RecordFailureAsync(string identifier, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var current = await ReadAsync(identifier, ct);
        var next = current is not null && current.WindowEndsAtUtc > now
            ? current with { Failures = current.Failures + 1 }
            : new Attempts(1, now.Add(LockoutWindow));

        await _cache.SetAsync(Key(identifier), JsonSerializer.SerializeToUtf8Bytes(next),
            new DistributedCacheEntryOptions { AbsoluteExpiration = next.WindowEndsAtUtc }, ct);
    }

    public Task ResetAsync(string identifier, CancellationToken ct) => _cache.RemoveAsync(Key(identifier), ct);

    private async Task<Attempts?> ReadAsync(string identifier, CancellationToken ct)
    {
        var bytes = await _cache.GetAsync(Key(identifier), ct);
        return bytes is null ? null : JsonSerializer.Deserialize<Attempts>(bytes);
    }

    private static string Key(string identifier)
    {
        var normalized = identifier.Trim().ToUpperInvariant();
        return "login:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
}
