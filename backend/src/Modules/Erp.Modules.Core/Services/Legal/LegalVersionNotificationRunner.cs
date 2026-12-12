using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Notifications;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Core.Services.Legal;

// Tells every user who must accept a newly published version (LEGAL_DOCUMENT_UPDATED, in-app and the user's channels).
// Recipients are the active users whose role requires the document (LegalRequirements), never desk-registered patients
// without an app account, and never a user who already accepted the version. Users are notified in batches, each in its
// own transaction with a per-version lock, so several API instances never notify one user twice and a crash resumes at
// the next pass; a user already holding the notice is skipped. The version is marked done when a batch comes back short.
public sealed class LegalVersionNotificationRunner
{
    public const int DefaultBatchSize = 500;

    // "LGLN": namespace of the per-version notification lock.
    private const int LockNamespace = 0x4C47_4C4E;

    private readonly CoreDbContext _db;
    private readonly NotificationDispatcher _dispatcher;
    private readonly ILogger<LegalVersionNotificationRunner> _logger;

    public LegalVersionNotificationRunner(CoreDbContext db, NotificationDispatcher dispatcher, ILogger<LegalVersionNotificationRunner> logger)
    {
        _db = db;
        _dispatcher = dispatcher;
        _logger = logger;
    }

    public async Task<int> RunOnceAsync(DateTimeOffset now, CancellationToken ct, int batchSize = DefaultBatchSize, int maxBatches = 20)
    {
        var pending = await _db.LegalDocumentVersions.AsNoTracking()
            .Where(v => v.Status == LegalVersionStatus.Published && v.NotificationsCompletedAtUtc == null)
            .OrderBy(v => v.PublishedAtUtc)
            .Select(v => v.Id)
            .ToListAsync(ct);

        var notified = 0;
        var batches = 0;
        foreach (var versionId in pending)
        {
            while (batches < maxBatches)
            {
                batches++;
                try
                {
                    var (sent, done) = (0, true);
                    await AfterCommit.DeferPushesAsync(async () => (sent, done) = await NotifyBatchAsync(versionId, now, Math.Max(1, batchSize), ct));
                    notified += sent;
                    if (done)
                        break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Notifying the users of legal document version {VersionId} failed; it resumes at the next pass.", versionId);
                    break;
                }
                finally
                {
                    _db.ChangeTracker.Clear();
                }
            }
        }

        return notified;
    }

    private async Task<(int Sent, bool Done)> NotifyBatchAsync(Guid versionId, DateTimeOffset now, int batchSize, CancellationToken ct)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var locked = await _db.Database
            .SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockNamespace}, {BitConverter.ToInt32(versionId.ToByteArray(), 0)}) AS \"Value\"")
            .SingleAsync(ct);
        if (!locked)
            return (0, true);

        var version = await _db.LegalDocumentVersions.FirstOrDefaultAsync(v => v.Id == versionId, ct);
        if (version is null || version.Status != LegalVersionStatus.Published || version.NotificationsCompletedAtUtc is not null)
            return (0, true);

        var document = await _db.LegalDocuments.AsNoTracking().FirstAsync(d => d.Id == version.LegalDocumentId, ct);
        var roles = Enum.GetValues<UserRole>()
            .Where(r => LegalRequirements.ForRole(r.ToString()).Any(q => q.DocumentType == document.DocumentType && q.Audience == document.Audience))
            .ToList();

        // A notice the user deleted still counts as sent.
        var marker = JsonSerializer.Serialize(new { versionId });
        var recipients = roles.Count == 0
            ? []
            : await _db.Users.AsNoTracking().IgnoreQueryFilters()
                .Where(u => roles.Contains(u.Role) && u.IsActive && !u.IsDeleted && !u.IsDeskRegistered &&
                            !_db.LegalAcceptances.Any(a => a.UserId == u.Id && a.DocumentVersionId == versionId) &&
                            !_db.Notifications.Any(n => n.RecipientUserId == u.Id &&
                                                        n.Type == NotificationTypeCatalog.LegalDocumentUpdated &&
                                                        n.MetadataJson != null && EF.Functions.JsonContains(n.MetadataJson, marker)))
                .OrderBy(u => u.Id)
                .Select(u => u.Id)
                .Take(batchSize)
                .ToListAsync(ct);

        var effective = version.EffectiveAtUtc ?? now;
        var message = effective > now
            ? $"A new version of \"{version.TitleEn}\" takes effect on {effective:yyyy-MM-dd}. Review and accept it in the app."
            : $"A new version of \"{version.TitleEn}\" is in force. Review and accept it in the app.";
        var metadata = JsonSerializer.Serialize(new
        {
            documentId = document.Id,
            versionId,
            documentType = document.DocumentType.ToString(),
            audience = document.Audience.ToString(),
            versionNumber = version.VersionNumber,
            effectiveAtUtc = effective
        });

        foreach (var userId in recipients)
            await _dispatcher.DispatchAsync(userId, NotificationTypeCatalog.LegalDocumentUpdated, "Legal Document Updated", message, metadata, ct);

        var done = recipients.Count < batchSize;
        if (done)
            version.CompleteNotifications(now);

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (recipients.Count, done);
    }
}

public sealed class LegalVersionNotificationService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<LegalVersionNotificationService> _logger;

    public LegalVersionNotificationService(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<LegalVersionNotificationService> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_configuration.GetValue<bool?>("Legal:NotificationsBackgroundEnabled") ?? true))
            return;

        var interval = TimeSpan.FromSeconds(Math.Max(10, _configuration.GetValue<int?>("Legal:NotificationPollSeconds") ?? 60));
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ErpTelemetry.RunJobAsync("legal-version-notifications", async ct =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    return await scope.ServiceProvider.GetRequiredService<LegalVersionNotificationRunner>().RunOnceAsync(DateTimeOffset.UtcNow, ct);
                }, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Legal document notification pass failed.");
            }
        }
    }
}
