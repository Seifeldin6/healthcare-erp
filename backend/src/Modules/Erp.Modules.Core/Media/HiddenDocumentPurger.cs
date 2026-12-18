using Erp.Modules.Core.Data;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Media;

// Deletes the stored objects of patient documents the patient hid, once Media:HiddenDocumentRetentionDays have passed.
// Only files of the patient document space whose document row is hidden qualify; chat files (consultation scope) and
// a saved copy's chat original are never touched. Files still in the media pipeline wait until it finishes.
public sealed class HiddenDocumentPurger
{
    private const int BatchSize = 100;

    private static readonly MediaFileStatus[] FinishedStatuses =
        [MediaFileStatus.Ready, MediaFileStatus.Rejected, MediaFileStatus.Failed, MediaFileStatus.Expired];

    private readonly CoreDbContext _db;
    private readonly IFileStorageService _storage;
    private readonly MediaOptions _options;
    private readonly ILogger<HiddenDocumentPurger> _logger;

    public HiddenDocumentPurger(CoreDbContext db, IFileStorageService storage, IOptions<MediaOptions> options, ILogger<HiddenDocumentPurger> logger)
    {
        _db = db;
        _storage = storage;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<int> PurgeDueAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (_options.HiddenDocumentRetentionDays is not { } retentionDays)
            return 0;

        var cutoff = now.AddDays(-Math.Max(0, retentionDays));
        var hiddenDocumentFileIds = _db.PatientDocuments.IgnoreQueryFilters()
            .Where(d => d.IsDeleted)
            .Select(d => d.StoredFileId);

        var due = await _db.StoredFiles
            .Where(f => f.ScopeType == MediaScopeTypes.PatientDocuments &&
                        f.HiddenAtUtc != null && f.HiddenAtUtc <= cutoff &&
                        f.PurgedAtUtc == null &&
                        FinishedStatuses.Contains(f.Status) &&
                        hiddenDocumentFileIds.Contains(f.Id))
            .OrderBy(f => f.HiddenAtUtc)
            .Take(BatchSize)
            .ToListAsync(ct);

        var purged = 0;
        foreach (var file in due)
        {
            try
            {
                foreach (var key in new[] { file.ObjectKey, file.ThumbnailKey, file.PreviewKey, file.QuarantineKey }.Where(k => !string.IsNullOrEmpty(k)))
                    await _storage.DeleteAsync(key!, ct);
            }
            catch (StorageUnavailableException ex)
            {
                _logger.LogWarning(ex, "Hidden document file {FileId} could not be purged now; it is retried on the next run.", file.Id);
                continue;
            }

            file.MarkPurged(now);
            await _db.SaveChangesAsync(ct);
            purged++;
        }

        return purged;
    }
}

public sealed class HiddenDocumentPurgeService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MediaOptions _options;
    private readonly ILogger<HiddenDocumentPurgeService> _logger;

    public HiddenDocumentPurgeService(IServiceScopeFactory scopeFactory, IOptions<MediaOptions> options, ILogger<HiddenDocumentPurgeService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_options.HiddenDocumentRetentionDays is null)
        {
            _logger.LogWarning("Media:HiddenDocumentRetentionDays is not set, so files of documents hidden by patients are kept indefinitely until a retention period is configured.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.HiddenDocumentPurgeIntervalMinutes)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var purged = await ErpTelemetry.RunJobAsync("hidden-document-purge", async ct =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    return await scope.ServiceProvider.GetRequiredService<HiddenDocumentPurger>().PurgeDueAsync(DateTimeOffset.UtcNow, ct);
                }, stoppingToken);
                if (purged > 0)
                    _logger.LogInformation("Purged the files of {Count} hidden patient documents.", purged);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Hidden document purge failed.");
            }
        }
    }
}
