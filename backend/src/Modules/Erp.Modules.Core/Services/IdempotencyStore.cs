using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services;

public sealed class IdempotencyStore : IIdempotencyStore
{
    private const int MaxClaimAttempts = 3;

    private readonly CoreDbContext _db;
    private readonly IdempotencyOptions _options;

    public IdempotencyStore(CoreDbContext db, IOptions<IdempotencyOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<IdempotencyClaim> ClaimAsync(Guid userId, string key, string requestFingerprint, string method, string path, CancellationToken ct)
    {
        for (var attempt = 0; attempt < MaxClaimAttempts; attempt++)
        {
            var now = DateTimeOffset.UtcNow;
            var lockedUntil = now.AddSeconds(Math.Max(5, _options.InProgressTimeoutSeconds));
            var expiresAt = now.AddHours(Math.Max(1, _options.RetentionHours));
            var recordId = Guid.NewGuid();
            var status = nameof(IdempotencyRecordStatus.InProgress);

            // The unique (UserId, Key) index makes the claim atomic across concurrent retries and API instances.
            var inserted = await _db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO core.idempotency_records ("Id", "UserId", "Key", "RequestFingerprint", "Method", "Path", "Status", "CreatedAtUtc", "LockedUntilUtc", "ExpiresAtUtc")
                VALUES ({recordId}, {userId}, {key}, {requestFingerprint}, {method}, {path}, {status}, {now}, {lockedUntil}, {expiresAt})
                ON CONFLICT ("UserId", "Key") DO NOTHING
                """, ct);
            if (inserted == 1)
                return new IdempotencyClaim(IdempotencyClaimOutcome.Claimed, recordId);

            var existing = await _db.IdempotencyRecords
                .AsNoTracking()
                .Where(r => r.UserId == userId && r.Key == key)
                .Select(r => new
                {
                    r.Id,
                    r.RequestFingerprint,
                    r.Status,
                    r.LockedUntilUtc,
                    r.ExpiresAtUtc,
                    r.ResponseStatusCode,
                    r.ResponseContentType,
                    r.ResponseLocation,
                    r.ResponseBody
                })
                .FirstOrDefaultAsync(ct);

            if (existing is null)
                continue;

            if (existing.ExpiresAtUtc <= now)
            {
                await _db.IdempotencyRecords
                    .Where(r => r.Id == existing.Id && r.ExpiresAtUtc <= now)
                    .ExecuteDeleteAsync(ct);
                continue;
            }

            if (!string.Equals(existing.RequestFingerprint, requestFingerprint, StringComparison.Ordinal))
                return new IdempotencyClaim(IdempotencyClaimOutcome.KeyReused, existing.Id);

            if (existing.Status == IdempotencyRecordStatus.Completed)
            {
                return new IdempotencyClaim(
                    IdempotencyClaimOutcome.Replay,
                    existing.Id,
                    new StoredIdempotentResponse(existing.ResponseStatusCode ?? 200, existing.ResponseContentType, existing.ResponseLocation, existing.ResponseBody));
            }

            if (existing.LockedUntilUtc > now)
                return new IdempotencyClaim(IdempotencyClaimOutcome.InProgress, existing.Id);

            var takenOver = await _db.IdempotencyRecords
                .Where(r => r.Id == existing.Id && r.Status == IdempotencyRecordStatus.InProgress && r.LockedUntilUtc <= now)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.LockedUntilUtc, lockedUntil), ct);
            if (takenOver == 1)
                return new IdempotencyClaim(IdempotencyClaimOutcome.Claimed, existing.Id);
        }

        return new IdempotencyClaim(IdempotencyClaimOutcome.InProgress, Guid.Empty);
    }

    public Task CompleteAsync(Guid recordId, StoredIdempotentResponse response, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return _db.IdempotencyRecords
            .Where(r => r.Id == recordId && r.Status == IdempotencyRecordStatus.InProgress)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, IdempotencyRecordStatus.Completed)
                .SetProperty(r => r.ResponseStatusCode, response.StatusCode)
                .SetProperty(r => r.ResponseContentType, response.ContentType)
                .SetProperty(r => r.ResponseLocation, response.Location)
                .SetProperty(r => r.ResponseBody, response.Body)
                .SetProperty(r => r.CompletedAtUtc, now), ct);
    }

    public Task ReleaseAsync(Guid recordId, CancellationToken ct)
        => _db.IdempotencyRecords
            .Where(r => r.Id == recordId && r.Status == IdempotencyRecordStatus.InProgress)
            .ExecuteDeleteAsync(ct);
}

public sealed class IdempotencyRecordCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IdempotencyOptions _options;
    private readonly ILogger<IdempotencyRecordCleanupService> _logger;

    public IdempotencyRecordCleanupService(IServiceScopeFactory scopeFactory, IOptions<IdempotencyOptions> options, ILogger<IdempotencyRecordCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.CleanupIntervalMinutes)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var deleted = await ErpTelemetry.RunJobAsync("idempotency-retention", ct => PurgeExpiredAsync(_scopeFactory, ct), stoppingToken);
                ErpTelemetry.RecordRetentionDeletes("idempotency_records", deleted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Idempotency record cleanup failed.");
            }
        }
    }

    internal static async Task<int> PurgeExpiredAsync(IServiceScopeFactory scopeFactory, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var now = DateTimeOffset.UtcNow;
        return await db.IdempotencyRecords.Where(r => r.ExpiresAtUtc <= now).ExecuteDeleteAsync(ct);
    }
}
