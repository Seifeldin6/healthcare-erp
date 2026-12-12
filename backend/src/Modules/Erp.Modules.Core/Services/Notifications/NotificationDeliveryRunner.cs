using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Notifications;

// Sends queued external deliveries. Deliveries are claimed with FOR UPDATE SKIP LOCKED (so several API instances never
// send the same one), at most Notifications:MaxConcurrencyPerChannel run at once per channel (a slow SMS provider cannot
// starve push), and a failed attempt is retried with exponential backoff until Notifications:MaxAttempts.
public sealed class NotificationDeliveryRunner
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationDeliveryRunner> _logger;

    public NotificationDeliveryRunner(IServiceScopeFactory scopeFactory, IOptions<NotificationOptions> options, ILogger<NotificationDeliveryRunner> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    // Returns how many deliveries were attempted.
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        IReadOnlyList<NotificationDelivery> claimed;
        using (var scope = _scopeFactory.CreateScope())
            claimed = await ClaimAsync(scope.ServiceProvider.GetRequiredService<CoreDbContext>(), ct);

        if (claimed.Count == 0)
            return 0;

        var parallelism = Math.Max(1, _options.MaxConcurrencyPerChannel);
        await Task.WhenAll(claimed.GroupBy(d => d.Channel).Select(group => Parallel.ForEachAsync(
            group.Select(d => d.Id),
            new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = ct },
            async (id, token) =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    await ProcessAsync(scope.ServiceProvider, id, token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The lease expires and the delivery is claimed again.
                    _logger.LogError(ex, "Delivery {DeliveryId} could not be processed.", id);
                }
            })));

        return claimed.Count;
    }

    private async Task<IReadOnlyList<NotificationDelivery>> ClaimAsync(CoreDbContext db, CancellationToken ct)
    {
        var entity = db.Model.FindEntityType(typeof(NotificationDelivery))!;
        var table = $"\"{entity.GetSchema()}\".\"{entity.GetTableName()}\"";
        var now = DateTimeOffset.UtcNow;
        var sql = $$"""
            UPDATE {{table}}
            SET "Status" = 'Sending', "LockedUntilUtc" = {0}, "Attempts" = "Attempts" + 1, "UpdatedAt" = {1}
            WHERE "Id" IN (
                SELECT "Id" FROM {{table}}
                WHERE (("Status" = 'Queued' AND "NextAttemptAtUtc" <= {1}) OR ("Status" = 'Sending' AND "LockedUntilUtc" < {1}))
                ORDER BY "NextAttemptAtUtc"
                LIMIT {2}
                FOR UPDATE SKIP LOCKED)
            RETURNING *
            """;

        return await db.NotificationDeliveries
            .FromSqlRaw(sql, now.AddSeconds(Math.Max(10, _options.LeaseSeconds)), now, Math.Max(1, _options.BatchSize))
            .AsNoTracking()
            .ToListAsync(ct);
    }

    private async Task ProcessAsync(IServiceProvider services, Guid deliveryId, CancellationToken ct)
    {
        var db = services.GetRequiredService<CoreDbContext>();
        var registry = services.GetRequiredService<NotificationChannelRegistry>();
        var now = DateTimeOffset.UtcNow;

        var delivery = await db.NotificationDeliveries.FirstAsync(d => d.Id == deliveryId, ct);
        if (delivery.Status != DeliveryStatus.Sending)
            return;

        if (!registry.IsEnabled(delivery.Channel))
        {
            delivery.Skip("CHANNEL_DISABLED", now);
            await db.SaveChangesAsync(ct);
            return;
        }

        var notification = await db.Notifications.AsNoTracking()
            .Where(n => n.Id == delivery.NotificationId)
            .Select(n => new { n.Id, n.Type, n.RecipientUserId, n.MetadataJson })
            .FirstOrDefaultAsync(ct);
        var user = notification is null
            ? null
            : await db.Users.AsNoTracking()
                .Where(u => u.Id == notification.RecipientUserId && u.IsActive)
                .Select(u => new { u.FullName, u.Email, u.PhoneNumber, u.PreferredLocale })
                .FirstOrDefaultAsync(ct);
        if (notification is null || user is null)
        {
            delivery.Skip("RECIPIENT_UNAVAILABLE", now);
            await db.SaveChangesAsync(ct);
            return;
        }

        // A guardian's copy of a dependent's notification is not sent once a desk ended the family link.
        if (PatientNotificationFanOut.DependentOf(notification.MetadataJson) is { } dependentId &&
            !await db.PatientGuardianships.AsNoTracking().AnyAsync(g =>
                g.DependentPatientId == dependentId &&
                g.EndedAtUtc == null &&
                db.Patients.Any(p => p.Id == g.GuardianPatientId && p.UserId == notification.RecipientUserId), ct))
        {
            delivery.Skip("FAMILY_LINK_ENDED", now);
            await db.SaveChangesAsync(ct);
            return;
        }

        var info = NotificationTypeCatalog.Resolve(notification.Type);
        var preferences = await db.NotificationPreferences.AsNoTracking()
            .Where(p => p.UserId == notification.RecipientUserId && p.Category == info.Category)
            .ToListAsync(ct);
        if (!NotificationPreferencePolicy.IsEnabled(info, delivery.Channel, preferences))
        {
            delivery.Skip("PREFERENCE_DISABLED", now);
            await db.SaveChangesAsync(ct);
            return;
        }

        DeliveryResult result;
        try
        {
            result = delivery.Channel == NotificationChannel.Push
                ? await SendPushAsync(db, services.GetRequiredService<IPushNotificationSender>(), notification.RecipientUserId, notification.Type, notification.Id, ct)
                : await SendTextAsync(db, services, delivery.Channel, notification.Type, user.FullName, user.Email, user.PhoneNumber, user.PreferredLocale,
                    NotificationTemplateRules.LinksFromMetadata(notification.MetadataJson), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "A {Channel} provider threw while sending delivery {DeliveryId}.", delivery.Channel, delivery.Id);
            result = DeliveryResult.Failed("PROVIDER_EXCEPTION", retryable: true);
        }

        now = DateTimeOffset.UtcNow;
        if (result.Success)
            delivery.MarkSent(result.ProviderMessageId, now);
        else if (result.ErrorCode is "NO_PUSH_TOKEN" or "NO_TEMPLATE" or "NO_RECIPIENT_ADDRESS")
            delivery.Skip(result.ErrorCode, now);
        else if (result.Retryable && delivery.Attempts < Math.Max(1, _options.MaxAttempts))
            delivery.Retry(result.ErrorCode ?? "UNKNOWN", now.Add(Backoff(delivery.Attempts)), now);
        else
            delivery.Fail(result.ErrorCode ?? "UNKNOWN", now);

        await db.SaveChangesAsync(ct);
    }

    private TimeSpan Backoff(int attempts)
    {
        var seconds = Math.Min(_options.BaseRetryDelaySeconds * Math.Pow(2, Math.Max(0, attempts - 1)), _options.MaxRetryDelaySeconds);
        return TimeSpan.FromSeconds(Math.Max(1, seconds));
    }

    private static async Task<DeliveryResult> SendPushAsync(
        CoreDbContext db,
        IPushNotificationSender sender,
        Guid userId,
        string type,
        Guid notificationId,
        CancellationToken ct)
    {
        var tokens = await db.UserPushTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);
        if (tokens.Count == 0)
            return DeliveryResult.Failed("NO_PUSH_TOKEN", retryable: false);

        // Generic title only: the type and id let the app fetch the details over the API.
        DeliveryResult? best = null;
        foreach (var token in tokens)
        {
            var result = await sender.SendAsync(new PushTarget(token.Platform.ToString(), token.Token), "New notification", type, notificationId, ct);
            if (result.InvalidTarget)
                token.Revoke(DateTimeOffset.UtcNow);

            if (result.Success)
                return result;

            // A retryable failure wins over a permanent one, so a transient provider problem is not lost.
            if (best is null || (result.Retryable && !best.Retryable))
                best = result;
        }

        return best!.InvalidTarget && tokens.All(t => t.RevokedAtUtc is not null)
            ? DeliveryResult.Failed("NO_PUSH_TOKEN", retryable: false)
            : best;
    }

    private async Task<DeliveryResult> SendTextAsync(
        CoreDbContext db,
        IServiceProvider services,
        NotificationChannel channel,
        string type,
        string fullName,
        string email,
        string phoneNumber,
        string locale,
        IReadOnlyDictionary<string, string>? links,
        CancellationToken ct)
    {
        var template = await NotificationTemplateResolver.ResolveAsync(db, type, channel, locale, ct);
        if (template is null)
            return DeliveryResult.Failed("NO_TEMPLATE", retryable: false);

        var appName = _options.AppName;
        var body = NotificationTemplateRules.Render(template.Body, fullName, appName, links);

        switch (channel)
        {
            case NotificationChannel.Email:
                // A desk-registered patient without an email has a reserved .invalid placeholder address.
                if (string.IsNullOrWhiteSpace(email) || Entities.User.IsPlaceholderEmail(email))
                    return DeliveryResult.Failed("NO_RECIPIENT_ADDRESS", retryable: false);
                return await services.GetRequiredService<IEmailSender>().SendAsync(
                    new EmailMessage(email, NotificationTemplateRules.Render(template.Subject ?? appName, fullName, appName), body), ct);

            case NotificationChannel.Sms:
                // A dependent registered without a phone of its own has a reserved placeholder number.
                if (string.IsNullOrWhiteSpace(phoneNumber) || Entities.User.IsPlaceholderPhone(phoneNumber))
                    return DeliveryResult.Failed("NO_RECIPIENT_ADDRESS", retryable: false);
                return await services.GetRequiredService<ISmsSender>().SendAsync(phoneNumber, body, ct);

            case NotificationChannel.WhatsApp:
                if (string.IsNullOrWhiteSpace(phoneNumber) || Entities.User.IsPlaceholderPhone(phoneNumber))
                    return DeliveryResult.Failed("NO_RECIPIENT_ADDRESS", retryable: false);
                return await services.GetRequiredService<IWhatsAppSender>().SendTemplateAsync(
                    phoneNumber,
                    $"{template.NotificationType.ToLowerInvariant()}_{template.Locale}",
                    new Dictionary<string, string> { ["fullName"] = fullName, ["appName"] = appName },
                    ct);

            default:
                return DeliveryResult.Failed("CHANNEL_UNSUPPORTED", retryable: false);
        }
    }
}

public sealed class NotificationDeliveryService : BackgroundService
{
    private readonly NotificationDeliveryRunner _runner;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationDeliveryService> _logger;

    public NotificationDeliveryService(NotificationDeliveryRunner runner, IOptions<NotificationOptions> options, ILogger<NotificationDeliveryService> logger)
    {
        _runner = runner;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.BackgroundDeliveryEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(_options.PollIntervalSeconds, 1, 300)));
        do
        {
            try
            {
                await ErpTelemetry.RunJobAsync("notification-delivery", async ct =>
                {
                    while (await _runner.RunOnceAsync(ct) >= Math.Max(1, _options.BatchSize))
                    {
                    }
                }, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Notification delivery pass failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
