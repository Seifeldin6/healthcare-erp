using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Notifications;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Handlers;

// The first service a tenant renders to a patient opens the patient's file at that tenant, so staff find the patient in
// the tenant's registry (search by name, file number) from then on.
public sealed class PatientFileOpeningHandler : INotificationHandler<ChargeableServiceRenderedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public PatientFileOpeningHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(ChargeableServiceRenderedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientFileOpeningHandler), async token =>
        {
            var patient = await _db.Patients.AsNoTracking()
                .Where(p => p.Id == notification.PatientId)
                .Select(p => new { p.Id, p.MergedIntoPatientId })
                .FirstOrDefaultAsync(token);
            if (patient is null || notification.TenantId == Guid.Empty)
                return;

            await PatientFileNumbers.EnsureOpenAsync(_db, notification.TenantId, patient.MergedIntoPatientId ?? patient.Id, notification.PerformedByUserId, token);
        }, ct);
}

// A walk-in at a tenant the patient has not approved for cross-tenant history gives that tenant's doctors only their own
// records of the patient. The patient (and every guardian with an open link, who approves for a dependent) is told once
// per tenant how to approve it in the app; a patient who approved, booked online there or revoked is never nagged.
public sealed class WalkInHistoryAccessNoticeHandler : INotificationHandler<WalkInBookingRecordedIntegrationEvent>
{
    private const int NoticeLockNamespace = 0x48_4E_4F_54;

    private readonly CoreDbContext _db;
    private readonly PatientNotificationFanOut _patients;

    public WalkInHistoryAccessNoticeHandler(CoreDbContext db, PatientNotificationFanOut patients)
    {
        _db = db;
        _patients = patients;
    }

    public Task Handle(WalkInBookingRecordedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(WalkInHistoryAccessNoticeHandler), async token =>
        {
            // Two walk-ins of one patient at one tenant are separate events, so the inbox does not serialize them; this
            // lock does, and the second handler then sees the first one's committed notice.
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({NoticeLockNamespace}, {Fold(notification.PatientId) ^ Fold(notification.TenantId)})", token);

            if (await _db.PatientTenantHistoryApprovals.AsNoTracking()
                    .AnyAsync(a => a.PatientId == notification.PatientId && a.TenantId == notification.TenantId, token))
                return;

            var tenantMarker = JsonSerializer.Serialize(new { tenantId = notification.TenantId });
            // Filters are ignored so a notice the patient deleted still counts as sent.
            var alreadyTold = await (from p in _db.Patients.IgnoreQueryFilters().AsNoTracking()
                                     join n in _db.Notifications.AsNoTracking() on p.UserId equals n.RecipientUserId
                                     where p.Id == notification.PatientId && !p.IsDeleted &&
                                           n.Type == NotificationTypeCatalog.HistoryAccessApprovalAvailable &&
                                           n.MetadataJson != null && EF.Functions.JsonContains(n.MetadataJson, tenantMarker)
                                     select n.Id).AnyAsync(token);
            if (alreadyTold)
                return;

            var tenantName = await _db.Tenants.AsNoTracking()
                .Where(t => t.Id == notification.TenantId)
                .Select(t => t.Name)
                .FirstOrDefaultAsync(token);
            if (tenantName is null)
                return;

            await _patients.DispatchAsync(
                notification.PatientId,
                NotificationTypeCatalog.HistoryAccessApprovalAvailable,
                "Your Records at Other Hospitals",
                $"{tenantName} recorded a visit for you. Its doctors see only their own records of you. To let them also see your records from other hospitals, approve {tenantName} in the app under History access.",
                name => $"{tenantName} recorded a visit for {name}. Its doctors see only their own records of {name}. To let them also see {name}'s records from other hospitals, approve {tenantName} for {name} in the app under History access.",
                JsonSerializer.Serialize(new { tenantId = notification.TenantId, bookingId = notification.BookingId }),
                token);
        }, ct);

    private static int Fold(Guid id)
    {
        var bytes = id.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
    }
}

// Patient experience notifications. Titles and messages are in-app only; external channels use the generic templates
// (BOOKING_REMINDER adds only the signed links), so no clinical detail ever leaves the app.
public sealed class PatientExperienceNotificationHandlers :
    INotificationHandler<BookingReminderDueIntegrationEvent>,
    INotificationHandler<WaitlistSlotOfferedIntegrationEvent>,
    INotificationHandler<ScheduleBlockConflictIntegrationEvent>,
    INotificationHandler<HospitalVisitCompletedIntegrationEvent>
{
    private readonly CoreDbContext _db;
    private readonly NotificationDispatcher _dispatcher;
    private readonly PatientNotificationFanOut _patients;
    private readonly NotificationOptions _options;

    public PatientExperienceNotificationHandlers(CoreDbContext db, NotificationDispatcher dispatcher, PatientNotificationFanOut patients, IOptions<NotificationOptions> options)
    {
        _db = db;
        _dispatcher = dispatcher;
        _patients = patients;
        _options = options.Value;
    }

    public Task Handle(BookingReminderDueIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientExperienceNotificationHandlers), async token =>
        {
            var baseUrl = _options.BookingActionBaseUrl?.Trim();
            string? Link(string action, string tokenValue) => string.IsNullOrWhiteSpace(baseUrl)
                ? null
                : $"{baseUrl}{(baseUrl.Contains('?') ? '&' : '?')}action={action}&token={Uri.EscapeDataString(tokenValue)}";

            await _patients.DispatchAsync(
                notification.PatientId,
                NotificationTemplateSeeder.BookingReminderType,
                "Appointment Reminder",
                $"You have an appointment on {notification.ScheduledStartUtc:yyyy-MM-dd HH:mm} UTC. Please confirm or cancel.",
                name => $"{name} has an appointment on {notification.ScheduledStartUtc:yyyy-MM-dd HH:mm} UTC. Please confirm or cancel.",
                JsonSerializer.Serialize(new
                {
                    bookingId = notification.BookingId,
                    hospitalCenterId = notification.HospitalCenterId,
                    scheduledStartUtc = notification.ScheduledStartUtc,
                    confirmToken = notification.ConfirmToken,
                    cancelToken = notification.CancelToken,
                    tokensExpireAtUtc = notification.TokensExpireAtUtc,
                    confirmUrl = Link("confirm", notification.ConfirmToken),
                    cancelUrl = Link("cancel", notification.CancelToken)
                }),
                token);
        }, ct);

    public Task Handle(WaitlistSlotOfferedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientExperienceNotificationHandlers), async token =>
        {
            await _patients.DispatchAsync(
                notification.PatientId,
                "WAITLIST_SLOT_OFFERED",
                "A Slot Is Available",
                $"A slot on {notification.SlotStartUtc:yyyy-MM-dd HH:mm} UTC is held for you until {notification.OfferExpiresAtUtc:HH:mm} UTC. Pay to confirm it.",
                name => $"A slot on {notification.SlotStartUtc:yyyy-MM-dd HH:mm} UTC is held for {name} until {notification.OfferExpiresAtUtc:HH:mm} UTC. Pay to confirm it.",
                JsonSerializer.Serialize(new
                {
                    waitlistEntryId = notification.WaitlistEntryId,
                    slotId = notification.SlotId,
                    bookingId = notification.BookingId,
                    hospitalCenterId = notification.HospitalCenterId,
                    slotStartUtc = notification.SlotStartUtc,
                    offerExpiresAtUtc = notification.OfferExpiresAtUtc
                }),
                token);
        }, ct);

    public Task Handle(ScheduleBlockConflictIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientExperienceNotificationHandlers), async token =>
        {
            var recipients = await _db.Users.AsNoTracking()
                .Where(u => u.IsActive && u.TenantId == notification.TenantId && (u.Role == UserRole.TenantAdmin || u.Role == UserRole.Reception))
                .Select(u => u.Id)
                .ToListAsync(token);
            if (notification.DoctorUserId is { } doctorUserId)
                recipients.Add(doctorUserId);

            await _dispatcher.DispatchManyAsync(
                recipients,
                "SCHEDULE_BLOCK_CONFLICT",
                "Bookings Inside a New Vacation or Holiday",
                $"{notification.AffectedBookingIds.Count} booking(s) fall inside a new vacation or holiday ({notification.StartUtc:yyyy-MM-dd HH:mm} to {notification.EndUtc:yyyy-MM-dd HH:mm} UTC). They were not cancelled; reschedule them with the patients.",
                JsonSerializer.Serialize(new
                {
                    blockId = notification.BlockId,
                    hospitalCenterId = notification.HospitalCenterId,
                    doctorUserId = notification.DoctorUserId,
                    bookingIds = notification.AffectedBookingIds
                }),
                token);
        }, ct);

    public Task Handle(HospitalVisitCompletedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientExperienceNotificationHandlers), async token =>
        {
            await _patients.DispatchAsync(
                notification.PatientId,
                "FEEDBACK_REQUESTED",
                "How Was Your Visit?",
                "Tell us about your visit. Your rating and comments are seen by the clinic only.",
                name => $"Tell us about {name}'s visit. Your rating and comments are seen by the clinic only.",
                JsonSerializer.Serialize(new { bookingId = notification.BookingId, hospitalCenterId = notification.HospitalCenterId }),
                token);
        }, ct);
}
