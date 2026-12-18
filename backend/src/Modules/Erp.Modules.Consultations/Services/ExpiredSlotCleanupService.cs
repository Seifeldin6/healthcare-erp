using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Consultations.Services;

public sealed class ExpiredSlotCleanupService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpiredSlotCleanupService> _logger;

    public ExpiredSlotCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpiredSlotCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ErpTelemetry.RunJobAsync("consultation-expiry", async ct =>
                {
                    await ReleaseExpiredHoldsAsync(ct);
                    await ExpireUnansweredRequestsAsync(ct);
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while releasing expired consultation slot holds.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken))
                break;
        }
    }

    internal async Task<int> ReleaseExpiredHoldsAsync(CancellationToken ct)
    {
        using var collector = IntegrationEventCollector.BeginScope();
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        var now = DateTimeOffset.UtcNow;

        var expiredSlots = await db.AvailabilitySlots
            .Where(s => !s.IsDeleted &&
                        s.Status == SlotStatus.Held &&
                        s.HeldUntilUtc != null &&
                        s.HeldUntilUtc <= now)
            .ToListAsync(ct);

        if (expiredSlots.Count == 0)
            return 0;

        var consultationIds = expiredSlots
            .Where(s => s.ConsultationId.HasValue)
            .Select(s => s.ConsultationId!.Value)
            .Distinct()
            .ToArray();

        if (consultationIds.Length > 0)
        {
            var expired = await db.Consultations
                .Where(c => consultationIds.Contains(c.Id) &&
                            !c.IsDeleted &&
                            (c.Status == ConsultationStatus.PendingApproval ||
                             c.Status == ConsultationStatus.AwaitingFeeApproval ||
                             c.Status == ConsultationStatus.AcceptedAwaitingPayment))
                .ToListAsync(ct);

            var profileIds = expired.Select(c => c.ConsultantProfileId).Distinct().ToArray();
            var consultantUsers = await db.ConsultantProfiles
                .AsNoTracking()
                .Where(p => profileIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.UserId, ct);

            foreach (var consultation in expired)
            {
                consultation.Expire();
                await ConsultationEndpoints.CloseChatRoomAsync(db, consultation.Id, ct);
                db.AddIntegrationEvent(new ConsultationExpiredIntegrationEvent(
                    consultation.Id,
                    consultation.PatientId,
                    consultantUsers.TryGetValue(consultation.ConsultantProfileId, out var userId) ? userId : null,
                    HoldExpiredReason,
                    now));
            }
        }

        foreach (var slot in expiredSlots)
            slot.Release();

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A concurrent payment or cancellation touched one of these rows; the next run retries with fresh state.
            return 0;
        }

        await scope.ServiceProvider.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(ct);
        return expiredSlots.Count;
    }

    // A request that was never answered, never approved or never paid within its window (1 to 72 hours, ExpiresAtUtc) is
    // expired here, so it stops granting clinical-summary access and can no longer be paid. Each request is expired in its
    // own transaction: one that fails (a concurrent accept, payment or cancellation, or a database error) is logged and
    // retried at the next run, and never stops the others.
    internal async Task<int> ExpireUnansweredRequestsAsync(CancellationToken ct)
    {
        using var collector = IntegrationEventCollector.BeginScope();
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        var now = DateTimeOffset.UtcNow;

        var dueIds = await db.Consultations.AsNoTracking()
            .Where(c => !c.IsDeleted && c.ExpiresAtUtc <= now && ExpirableStatuses.Contains(c.Status))
            .OrderBy(c => c.ExpiresAtUtc)
            .ThenBy(c => c.Id)
            .Take(500)
            .Select(c => c.Id)
            .ToListAsync(ct);

        var expiredCount = 0;
        foreach (var consultationId in dueIds)
        {
            try
            {
                if (await ExpireRequestAsync(db, consultationId, now, ct))
                    expiredCount++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // A concurrent accept, payment or cancellation touched the row; the next run retries with fresh state.
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "Consultation request {ConsultationId} could not be expired; it is retried at the next run.", consultationId);
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }

        if (expiredCount > 0)
            await scope.ServiceProvider.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(ct);
        return expiredCount;
    }

    private static readonly ConsultationStatus[] ExpirableStatuses =
    [
        ConsultationStatus.Pending,
        ConsultationStatus.PendingApproval,
        ConsultationStatus.AwaitingFeeApproval,
        ConsultationStatus.AcceptedAwaitingPayment
    ];

    private static async Task<bool> ExpireRequestAsync(ConsultationsDbContext db, Guid consultationId, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var consultation = await db.Consultations
            .FirstOrDefaultAsync(c => c.Id == consultationId && !c.IsDeleted && c.ExpiresAtUtc <= now && ExpirableStatuses.Contains(c.Status), ct);
        if (consultation is null)
            return false;

        var consultantUserId = await db.ConsultantProfiles.AsNoTracking()
            .Where(p => p.Id == consultation.ConsultantProfileId)
            .Select(p => (Guid?)p.UserId)
            .FirstOrDefaultAsync(ct);
        var heldSlots = await db.AvailabilitySlots
            .Where(s => !s.IsDeleted && s.ConsultationId == consultationId && s.Status == SlotStatus.Held)
            .ToListAsync(ct);

        consultation.Expire();
        await ConsultationEndpoints.CloseChatRoomAsync(db, consultation.Id, ct);
        db.AddIntegrationEvent(new ConsultationExpiredIntegrationEvent(
            consultation.Id,
            consultation.PatientId,
            consultantUserId,
            RequestExpiredReason,
            now));
        foreach (var slot in heldSlots)
            slot.Release();

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private const string HoldExpiredReason = "The calendar slot hold expired before payment.";
    private const string RequestExpiredReason = "The consultation request window ended before it was accepted and paid.";
}
