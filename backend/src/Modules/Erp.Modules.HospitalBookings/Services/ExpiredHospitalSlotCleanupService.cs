using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.HospitalBookings.Services;

public sealed class ExpiredHospitalSlotCleanupService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpiredHospitalSlotCleanupService> _logger;

    public ExpiredHospitalSlotCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpiredHospitalSlotCleanupService> logger)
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
                _logger.LogError(ex, "Error while releasing expired hospital schedule slot holds.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken))
                break;
        }
    }

    internal async Task<int> ReleaseExpiredHoldsAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var now = DateTimeOffset.UtcNow;

        var expiredSlotIds = await db.ScheduleSlots
            .AsNoTracking()
            .Where(s => !s.IsDeleted &&
                        s.Status == HospitalSlotStatus.Held &&
                        s.HeldUntilUtc != null &&
                        s.HeldUntilUtc <= now)
            .Select(s => s.Id)
            .ToListAsync(ct);

        if (expiredSlotIds.Count == 0)
            return 0;

        var releasedCount = await db.ScheduleSlots
            .Where(s => expiredSlotIds.Contains(s.Id) &&
                        !s.IsDeleted &&
                        s.Status == HospitalSlotStatus.Held &&
                        s.HeldUntilUtc != null &&
                        s.HeldUntilUtc <= now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.Status, HospitalSlotStatus.Available)
                .SetProperty(s => s.HeldUntilUtc, (DateTimeOffset?)null)
                .SetProperty(s => s.HeldByPatientId, (Guid?)null)
                .SetProperty(s => s.UpdatedAt, now), ct);

        if (releasedCount > 0)
        {
            await db.Bookings
                .Where(b => b.ScheduleSlotId != null &&
                            expiredSlotIds.Contains(b.ScheduleSlotId.Value) &&
                            !b.IsDeleted &&
                            b.Status == BookingStatus.PendingPayment &&
                            b.PaymentStatus == BookingPaymentStatus.Pending)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(b => b.Status, BookingStatus.Cancelled)
                    .SetProperty(b => b.CancelledAtUtc, now)
                    .SetProperty(b => b.CancellationReason, "Slot hold expired prior to payment confirmation.")
                    .SetProperty(b => b.UpdatedAt, now), ct);
        }

        return releasedCount;
    }
}
