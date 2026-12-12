using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Observability;
using Erp.SharedKernel.Payments;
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
                await ErpTelemetry.RunJobAsync("booking-hold-expiry", async ct =>
                {
                    await ReleaseExpiredHoldsAsync(ct);
                    await CancelStalePendingChargesAsync(ct);
                }, stoppingToken);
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
        using var collector = IntegrationEventCollector.BeginScope();
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var now = DateTimeOffset.UtcNow;

        List<HospitalBooking> cancelled;
        int releasedCount;
        List<Guid> releasedFutureSlotIds;

        // Slot release, booking cancellation and the system history rows commit together or not at all.
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var expiredSlots = await db.ScheduleSlots
                .Where(s => !s.IsDeleted &&
                            s.Status == HospitalSlotStatus.Held &&
                            s.HeldUntilUtc != null &&
                            s.HeldUntilUtc <= now)
                .ToListAsync(ct);

            if (expiredSlots.Count == 0)
                return 0;

            var expiredSlotIds = expiredSlots.Select(s => s.Id).ToArray();
            cancelled = await db.Bookings
                .Where(b => b.ScheduleSlotId != null &&
                            expiredSlotIds.Contains(b.ScheduleSlotId.Value) &&
                            !b.IsDeleted &&
                            b.Status == BookingStatus.PendingPayment &&
                            b.PaymentStatus == BookingPaymentStatus.Pending)
                .ToListAsync(ct);

            foreach (var slot in expiredSlots)
                slot.Release();

            var centerIds = cancelled.Select(b => b.HospitalCenterId).Distinct().ToArray();
            var tenantByCenter = await db.HospitalCenters
                .AsNoTracking()
                .Where(h => centerIds.Contains(h.Id))
                .ToDictionaryAsync(h => h.Id, h => h.TenantId, ct);

            foreach (var booking in cancelled)
            {
                booking.MarkCancelled(HoldExpiredReason, SystemActor.UserId);
                db.BookingHistories.Add(BookingHistory.Create(
                    booking.Id,
                    BookingHistoryAction.Cancelled,
                    SystemActor.UserId,
                    SystemActor.Role,
                    previousSlotId: booking.ScheduleSlotId,
                    previousStartUtc: booking.ScheduledStartUtc,
                    notes: HoldExpiredReason));
                db.AddIntegrationEvent(new HospitalBookingCancelledIntegrationEvent(
                    booking.Id,
                    booking.PatientId,
                    null,
                    IsOnlinePayment: false,
                    IsRefundEligible: false,
                    SystemActor.Role,
                    SystemActor.UserId,
                    HoldExpiredReason,
                    now,
                    tenantByCenter.TryGetValue(booking.HospitalCenterId, out var tenantId) ? tenantId : null));
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // A concurrent booking or payment touched one of these rows; the next run retries with fresh state.
                await tx.RollbackAsync(ct);
                return 0;
            }

            // An unpaid waitlist offer lapses with its hold; the slot then goes to the next waiting patient.
            var cancelledIds = cancelled.Select(b => (Guid?)b.Id).ToArray();
            if (cancelledIds.Length > 0)
            {
                await db.WaitlistEntries
                    .Where(w => cancelledIds.Contains(w.OfferedBookingId) && w.Status == WaitlistStatus.Offered)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(w => w.Status, WaitlistStatus.Expired)
                        .SetProperty(w => w.UpdatedAt, now), ct);
            }

            await tx.CommitAsync(ct);
            releasedCount = expiredSlots.Count;
            releasedFutureSlotIds = expiredSlots.Where(s => s.StartAtUtc > now).Select(s => s.Id).ToList();
        }

        await scope.ServiceProvider.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(ct);

        var offers = scope.ServiceProvider.GetRequiredService<WaitlistOffers>();
        foreach (var slotId in releasedFutureSlotIds)
            await offers.TryOfferAsync(slotId, ct);

        return releasedCount;
    }

    // An online booking stays PendingPayment on a claimed (Booked) slot only while its charge request runs; one still there
    // after Payments:PendingChargeTimeoutMinutes lost that request mid-charge. The gateway outcome is unknown, so the
    // booking is cancelled (System actor), the slot released, and Core records the payment for manual review.
    internal async Task<int> CancelStalePendingChargesAsync(CancellationToken ct)
    {
        using var collector = IntegrationEventCollector.BeginScope();
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        var options = scope.ServiceProvider.GetRequiredService<PaymentOptions>();
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-Math.Max(1, options.PendingChargeTimeoutMinutes));

        var stale = await db.Bookings
            .AsNoTracking()
            .Where(b => !b.IsDeleted &&
                        b.BookingType == BookingType.Online &&
                        b.Status == BookingStatus.PendingPayment &&
                        b.PaymentStatus == BookingPaymentStatus.Pending &&
                        b.ScheduleSlotId != null &&
                        db.ScheduleSlots.Any(s => s.Id == b.ScheduleSlotId &&
                                                  s.Status == HospitalSlotStatus.Booked &&
                                                  s.UpdatedAt < cutoff))
            .Select(b => new
            {
                b.Id,
                SlotId = b.ScheduleSlotId!.Value,
                TenantId = db.HospitalCenters.Where(h => h.Id == b.HospitalCenterId).Select(h => h.TenantId).FirstOrDefault()
            })
            .ToListAsync(ct);

        if (stale.Count == 0)
            return 0;

        // One booking that fails (a concurrent change, a database error) is logged and retried at the next pass; it never
        // stops the sweep of the others.
        var providerName = scope.ServiceProvider.GetService<IPaymentGateway>()?.ProviderName ?? string.Empty;
        var swept = 0;
        foreach (var booking in stale)
        {
            try
            {
                await BookingEndpoints.CancelAfterUnconfirmedChargeAsync(
                    db,
                    booking.Id,
                    booking.SlotId,
                    booking.TenantId,
                    transactionId: null,
                    paymentId: Guid.NewGuid(),
                    providerName,
                    StaleChargeReason,
                    SystemActor.UserId,
                    SystemActor.Role);
                swept++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "Stale online charge of booking {BookingId} could not be swept; it is retried at the next pass.", booking.Id);
                db.ChangeTracker.Clear();
            }
        }

        await scope.ServiceProvider.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(ct);
        return swept;
    }

    private const string HoldExpiredReason = "Slot hold expired prior to payment confirmation.";
    private const string StaleChargeReason = "The online payment never recorded an outcome; the booking was not confirmed.";
}
