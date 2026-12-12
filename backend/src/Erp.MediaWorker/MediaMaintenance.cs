using Erp.Modules.Core.Data;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.MediaWorker;

public sealed class MediaMaintenance
{
    private const int BatchSize = 100;

    private readonly CoreDbContext _db;
    private readonly IFileStorageService _storage;
    private readonly MediaOptions _options;
    private readonly ILogger<MediaMaintenance> _logger;

    public MediaMaintenance(CoreDbContext db, IFileStorageService storage, IOptions<MediaOptions> options, ILogger<MediaMaintenance> logger)
    {
        _db = db;
        _storage = storage;
        _options = options.Value;
        _logger = logger;
    }

    // Upload links that were never confirmed release their quota reservation; a half-written object is removed.
    public async Task<int> ExpireUnconfirmedUploadsAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddMinutes(-_options.ConfirmWindowMinutes);
        var stale = await _db.StoredFiles
            .Where(f => f.Status == MediaFileStatus.PendingUpload && f.CreatedAt < cutoff)
            .OrderBy(f => f.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var file in stale)
        {
            file.Expire(now);
            try
            {
                await _storage.DeleteAsync(file.QuarantineKey, ct);
            }
            catch (StorageUnavailableException ex)
            {
                _logger.LogWarning(ex, "Expired upload {FileId} left its quarantined object for the lifecycle rule.", file.Id);
            }
        }

        if (stale.Count > 0)
            await _db.SaveChangesAsync(ct);
        return stale.Count;
    }
}
