using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Observability;
using Erp.SharedKernel.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.HospitalBookings.Services;

// Offers a released slot to the waitlist: the first waiting patient for that doctor, branch and local day who may hold
// it under the booking rules (at most one slot per doctor per day and three active holds) gets the slot held with a
// pending booking until the offer expires. The patient accepts by paying through the normal online booking flow; an
// unpaid offer expires with the hold, and the slot goes to the next patient.
public sealed class WaitlistOffers
{
    private readonly HospitalBookingsDbContext _db;
    private readonly HospitalBookingsOptions _options;
    private readonly PaymentOptions _payments;
    private readonly IIntegrationEventDispatcher _events;
    private readonly ILogger<WaitlistOffers> _logger;

    public WaitlistOffers(
        HospitalBookingsDbContext db,
        IOptions<HospitalBookingsOptions> options,
        PaymentOptions payments,
        IIntegrationEventDispatcher events,
        ILogger<WaitlistOffers> logger)
    {
        _db = db;
        _options = options.Value;
        _payments = payments;
        _events = events;
        _logger = logger;
    }

    // Best effort after the release has committed: a failure leaves the slot available to everyone, never inconsistent.
    public async Task<Guid?> TryOfferAsync(Guid slotId, CancellationToken ct)
    {
        try
        {
            var offered = await OfferAsync(slotId, ct);
            if (offered is not null)
                await _events.FlushPendingAsync(ct);
            return offered;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The released slot {SlotId} could not be offered to the waitlist.", slotId);
            _db.ChangeTracker.Clear();
            return null;
        }
    }

    private async Task<Guid?> OfferAsync(Guid slotId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var slot = await _db.ScheduleSlots.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == slotId && !s.IsDeleted && s.Status == HospitalSlotStatus.Available && s.StartAtUtc > now, ct);
        if (slot is null)
            return null;

        var timeZone = _options.ResolveTimeZone();
        var day = ScheduleRules.LocalDate(slot.StartAtUtc, timeZone);
        var (dayStart, dayEnd) = ScheduleRules.LocalDayRange(day, timeZone);
        var candidates = await _db.WaitlistEntries.AsNoTracking()
            .Where(w => w.HospitalCenterId == slot.HospitalCenterId && w.DoctorUserId == slot.DoctorUserId &&
                        w.PreferredDate == day && w.Status == WaitlistStatus.Waiting)
            .OrderBy(w => w.CreatedAt)
            .ThenBy(w => w.Id)
            .Take(20)
            .Select(w => new { w.Id, w.PatientId, w.TenantId })
            .ToListAsync(ct);

        foreach (var candidate in candidates)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            // Same per-patient lock and limit check as the hold route and the online booking claim.
            await PatientBookingLimits.LockAsync(_db, candidate.PatientId, ct);
            if (!await PatientBookingLimits.AllowsAsync(_db, candidate.PatientId, slot.DoctorUserId, slot.StartAtUtc, timeZone, null, ct))
            {
                await tx.RollbackAsync(ct);
                continue;
            }

            var expiresAt = now.AddMinutes(Math.Max(5, _options.WaitlistOfferMinutes));
            if (expiresAt > slot.StartAtUtc)
                expiresAt = slot.StartAtUtc;

            var claimed = await _db.ScheduleSlots
                .Where(s => s.Id == slot.Id && s.Status == HospitalSlotStatus.Available && s.StartAtUtc > now && !s.IsDeleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Status, HospitalSlotStatus.Held)
                    .SetProperty(s => s.HeldUntilUtc, expiresAt)
                    .SetProperty(s => s.HeldByPatientId, candidate.PatientId)
                    .SetProperty(s => s.UpdatedAt, now), ct);
            if (claimed == 0)
            {
                await tx.RollbackAsync(ct);
                return null;
            }

            var queueNumber = await ScheduleConcurrency.NextQueueNumberAsync(_db, slot.HospitalCenterId, slot.DepartmentId, slot.StartAtUtc, ct);
            var booking = HospitalBooking.CreatePendingOnline(
                $"HB-{DateTimeOffset.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                slot.HospitalCenterId,
                slot.DepartmentId,
                slot.Id,
                candidate.PatientId,
                slot.DoctorUserId,
                slot.DoctorName,
                slot.Specialty,
                BookingPriority.Normal,
                slot.ConsultationFee,
                _payments.Currency,
                slot.StartAtUtc,
                slot.EndAtUtc,
                queueNumber);
            _db.Bookings.Add(booking);
            _db.BookingHistories.Add(BookingHistory.Create(
                booking.Id,
                BookingHistoryAction.WaitlistOffered,
                SystemActor.UserId,
                SystemActor.Role,
                newSlotId: slot.Id,
                newStartUtc: slot.StartAtUtc,
                notes: $"Slot offered from the waitlist and held until {expiresAt:O}; awaiting payment."));

            var entry = await _db.WaitlistEntries.FirstAsync(w => w.Id == candidate.Id, ct);
            entry.Offer(slot.Id, booking.Id, expiresAt, now);
            _db.AddIntegrationEvent(new WaitlistSlotOfferedIntegrationEvent(
                entry.Id, candidate.PatientId, candidate.TenantId, slot.HospitalCenterId, slot.Id, booking.Id, slot.StartAtUtc, expiresAt));

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return entry.Id;
        }

        return null;
    }
}

// Sends one reminder per confirmed booking, ReminderHoursBefore ahead of its start. Each booking is claimed by a
// conditional update in the same transaction that writes the reminder event, so several API instances never send twice.
// A booking that fails is logged and retried at the next pass; it never stops the reminders of the others.
public sealed class BookingReminderRunner
{
    private readonly HospitalBookingsDbContext _db;
    private readonly BookingActionTokens _tokens;
    private readonly HospitalBookingsOptions _options;
    private readonly IIntegrationEventDispatcher _events;
    private readonly ILogger<BookingReminderRunner> _logger;

    public BookingReminderRunner(
        HospitalBookingsDbContext db,
        BookingActionTokens tokens,
        IOptions<HospitalBookingsOptions> options,
        IIntegrationEventDispatcher events,
        ILogger<BookingReminderRunner> logger)
    {
        _db = db;
        _tokens = tokens;
        _options = options.Value;
        _events = events;
        _logger = logger;
    }

    public async Task<int> RunOnceAsync(DateTimeOffset now, CancellationToken ct)
    {
        var horizon = now.AddHours(Math.Max(1, _options.ReminderHoursBefore));
        var due = await (from b in _db.Bookings.AsNoTracking()
                         join h in _db.HospitalCenters.AsNoTracking() on b.HospitalCenterId equals h.Id
                         where b.Status == BookingStatus.Confirmed && b.ReminderSentAtUtc == null && !b.IsDeleted &&
                               b.ScheduledStartUtc > now && b.ScheduledStartUtc <= horizon
                         orderby b.ScheduledStartUtc
                         select new { b.Id, b.PatientId, b.HospitalCenterId, b.ScheduledStartUtc, h.TenantId })
            .Take(200)
            .ToListAsync(ct);

        var sent = 0;
        foreach (var booking in due)
        {
            try
            {
                await using var tx = await _db.Database.BeginTransactionAsync(ct);
                var claimed = await _db.Bookings
                    .Where(b => b.Id == booking.Id && b.ReminderSentAtUtc == null && b.Status == BookingStatus.Confirmed)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(b => b.ReminderSentAtUtc, now), ct);
                if (claimed == 0)
                {
                    await tx.RollbackAsync(ct);
                    continue;
                }

                var expires = booking.ScheduledStartUtc;
                _db.AddIntegrationEvent(new BookingReminderDueIntegrationEvent(
                    booking.Id,
                    booking.PatientId,
                    booking.TenantId,
                    booking.HospitalCenterId,
                    booking.ScheduledStartUtc,
                    _tokens.Issue(BookingActionPurposes.ConfirmAttendance, booking.Id, expires),
                    _tokens.Issue(BookingActionPurposes.Cancel, booking.Id, expires),
                    expires));
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "The reminder of booking {BookingId} could not be recorded; it is retried at the next pass.", booking.Id);
                _db.ChangeTracker.Clear();
            }
        }

        if (sent > 0)
            await _events.FlushPendingAsync(ct);
        return sent;
    }
}

public sealed class BookingReminderService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly HospitalBookingsOptions _options;
    private readonly ILogger<BookingReminderService> _logger;

    public BookingReminderService(IServiceScopeFactory scopeFactory, IOptions<HospitalBookingsOptions> options, ILogger<BookingReminderService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.RemindersBackgroundEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(30, _options.ReminderPollSeconds)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ErpTelemetry.RunJobAsync("booking-reminders", async ct =>
                {
                    using var collector = IntegrationEventCollector.BeginScope();
                    using var scope = _scopeFactory.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<BookingReminderRunner>().RunOnceAsync(DateTimeOffset.UtcNow, ct);
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while sending appointment reminders.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken))
                break;
        }
    }
}
