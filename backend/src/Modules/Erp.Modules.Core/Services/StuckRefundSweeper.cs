using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Observability;
using Erp.SharedKernel.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Core.Services;

// A refund claimed into Refunding whose gateway call never finished (crash or lost response) would otherwise stay stuck:
// after Payments:RefundingTimeoutMinutes it moves to RequiresManualReview and the refund owner is notified. A checkout
// whose payment is still Pending after Payments:PendingChargeTimeoutMinutes lost its request mid-charge (process crash);
// the gateway outcome is unknown, so it moves to RequiresManualReview the same way.
public sealed class StuckRefundSweeper
{
    private readonly CoreDbContext _db;
    private readonly NotificationDispatcher _notifications;
    private readonly PaymentOptions _options;
    private readonly ILogger<StuckRefundSweeper> _logger;

    public StuckRefundSweeper(CoreDbContext db, NotificationDispatcher notifications, PaymentOptions options, ILogger<StuckRefundSweeper> logger)
    {
        _db = db;
        _notifications = notifications;
        _options = options;
        _logger = logger;
    }

    public async Task<int> SweepAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;

        var swept = await MoveToManualReviewAsync(
            PaymentStatus.Refunding,
            now.AddMinutes(-Math.Max(1, _options.RefundingTimeoutMinutes)),
            "Refund did not complete at the payment gateway in time; verify the refund status with the gateway before retrying.",
            "REFUND_STUCK",
            "Refund needs review",
            "A refund did not complete at the payment gateway and was moved to manual review.",
            now,
            ct);

        swept += await MoveToManualReviewAsync(
            PaymentStatus.Pending,
            now.AddMinutes(-Math.Max(1, _options.PendingChargeTimeoutMinutes)),
            "The checkout never recorded a charge outcome; reconcile the charge with the gateway before refunding or retrying.",
            "PAYMENT_REQUIRES_MANUAL_REVIEW",
            "Payment Requires Manual Review",
            "A payment did not record its gateway outcome and was moved to manual review.",
            now,
            ct);

        return swept;
    }

    private async Task<int> MoveToManualReviewAsync(
        PaymentStatus fromStatus,
        DateTimeOffset cutoff,
        string reason,
        string notificationType,
        string notificationTitle,
        string notificationMessage,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var stuck = await _db.Payments
            .AsNoTracking()
            .Where(p => !p.IsDeleted && p.Status == fromStatus && p.UpdatedAt < cutoff)
            .Select(p => new { p.Id, p.TenantId, p.ProviderUserId, p.ReferenceModule, p.ReferenceEntityId })
            .ToListAsync(ct);

        // Each payment moves with its audit row in its own transaction. One that fails is logged and retried at the next
        // pass; a failed notification is logged and never undoes the committed move. Neither stops the other payments.
        var swept = 0;
        foreach (var payment in stuck)
        {
            try
            {
                await using (var tx = await _db.Database.BeginTransactionAsync(ct))
                {
                    var moved = await _db.Payments
                        .Where(p => p.Id == payment.Id && p.Status == fromStatus && p.UpdatedAt < cutoff)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(p => p.Status, PaymentStatus.RequiresManualReview)
                            .SetProperty(p => p.ManualReviewReason, reason)
                            .SetProperty(p => p.UpdatedAt, now), ct);

                    if (moved == 0)
                        continue;

                    _db.AuditLogs.Add(AuditLog.Create(
                        null,
                        payment.TenantId,
                        ModuleNames.Core,
                        "Payment",
                        payment.Id.ToString(),
                        AuditActionType.PaymentRequiresManualReview,
                        JsonSerializer.Serialize(new { Status = fromStatus.ToString() }),
                        JsonSerializer.Serialize(new { Status = PaymentStatus.RequiresManualReview.ToString() }),
                        reason));
                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                }

                swept++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "Payment {PaymentId} could not be moved to manual review; it is retried at the next pass.", payment.Id);
                _db.ChangeTracker.Clear();
                continue;
            }

            try
            {
                var recipients = await ResolveRefundOwnersAsync(_db, payment.ReferenceModule, payment.TenantId, payment.ProviderUserId, ct);
                await _notifications.DispatchManyAsync(
                    recipients,
                    notificationType,
                    notificationTitle,
                    notificationMessage,
                    JsonSerializer.Serialize(new { PaymentId = payment.Id, payment.ReferenceModule, payment.ReferenceEntityId }),
                    ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "The manual review notification for payment {PaymentId} could not be sent.", payment.Id);
                _db.ChangeTracker.Clear();
            }
        }

        return swept;
    }

    internal static async Task<IReadOnlyList<Guid>> ResolveRefundOwnersAsync(CoreDbContext db, string referenceModule, Guid? tenantId, Guid? providerUserId, CancellationToken ct)
    {
        if (referenceModule == ModuleNames.Consultations)
            return providerUserId.HasValue ? [providerUserId.Value] : [];

        if (!tenantId.HasValue)
            return [];

        return await db.Users
            .AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.Role == UserRole.TenantAdmin && u.IsActive && !u.IsDeleted)
            .Select(u => u.Id)
            .ToListAsync(ct);
    }
}

public sealed class StuckRefundSweeperService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PaymentOptions _options;
    private readonly ILogger<StuckRefundSweeperService> _logger;

    public StuckRefundSweeperService(IServiceScopeFactory scopeFactory, PaymentOptions options, ILogger<StuckRefundSweeperService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, _options.RefundSweepIntervalSeconds)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var swept = await ErpTelemetry.RunJobAsync("stuck-payment-sweep", async ct =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    return await scope.ServiceProvider.GetRequiredService<StuckRefundSweeper>().SweepAsync(ct);
                }, stoppingToken);
                if (swept > 0)
                    _logger.LogWarning("Moved {Count} stuck refunds to manual review.", swept);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Stuck refund sweep failed.");
            }
        }
    }
}
