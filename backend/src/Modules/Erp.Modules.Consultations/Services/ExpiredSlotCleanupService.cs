using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Enums;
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
                await ReleaseExpiredHoldsAsync(stoppingToken);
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
            var consultations = await db.Consultations
                .Where(c => consultationIds.Contains(c.Id) &&
                            !c.IsDeleted &&
                            (c.Status == ConsultationStatus.PendingApproval ||
                             c.Status == ConsultationStatus.AcceptedAwaitingPayment))
                .ToListAsync(ct);

            foreach (var consultation in consultations)
                consultation.Expire();
        }

        foreach (var slot in expiredSlots)
            slot.Release();

        await db.SaveChangesAsync(ct);
        return expiredSlots.Count;
    }
}
