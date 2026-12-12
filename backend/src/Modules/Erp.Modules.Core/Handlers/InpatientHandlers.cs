using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

// Inpatient notifications (category Inpatient: sensitive, never SMS or WhatsApp). In-app texts carry the admission
// number only, never clinical content; no notification goes to a guardian's account, and a death is never pushed to the
// patient's account. An admission also opens the patient's file at the tenant, as the first chargeable service does.
public sealed class InpatientNotificationHandlers :
    INotificationHandler<AdmissionRequestedIntegrationEvent>,
    INotificationHandler<PatientAdmittedIntegrationEvent>,
    INotificationHandler<DischargeOrderedIntegrationEvent>,
    INotificationHandler<InpatientDischargedIntegrationEvent>,
    INotificationHandler<EarlyWarningEscalatedIntegrationEvent>,
    INotificationHandler<MedicationDuplicateFlaggedIntegrationEvent>,
    INotificationHandler<HandoverPendingIntegrationEvent>
{
    private readonly CoreDbContext _db;
    private readonly NotificationDispatcher _dispatcher;

    public InpatientNotificationHandlers(CoreDbContext db, NotificationDispatcher dispatcher)
    {
        _db = db;
        _dispatcher = dispatcher;
    }

    public Task Handle(AdmissionRequestedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(InpatientNotificationHandlers), async token =>
        {
            var recipients = await DeskUsersAsync(notification.TenantId, includeAdmins: true, token);
            recipients.AddRange(notification.RecipientUserIds);
            await _dispatcher.DispatchManyAsync(recipients, "ADMISSION_REQUESTED", "Admission Requested",
                $"A new {notification.AdmissionType.ToLowerInvariant()} admission request is waiting for a bed.",
                JsonSerializer.Serialize(new { admissionRequestId = notification.AdmissionRequestId, branchId = notification.BranchId }), token);
        }, ct);

    public Task Handle(PatientAdmittedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(InpatientNotificationHandlers), async token =>
        {
            var patient = await _db.Patients.AsNoTracking()
                .Where(p => p.Id == notification.PatientId)
                .Select(p => new { p.Id, p.MergedIntoPatientId })
                .FirstOrDefaultAsync(token);
            if (patient is not null)
                await PatientFileNumbers.EnsureOpenAsync(_db, notification.TenantId, patient.MergedIntoPatientId ?? patient.Id, notification.AdmittedByUserId, token);

            await _dispatcher.DispatchManyAsync(notification.RecipientUserIds, "PATIENT_ADMITTED", "Patient Admitted",
                $"Admission {notification.AdmissionNumber} was opened under your care.",
                JsonSerializer.Serialize(new { admissionId = notification.AdmissionId, wardId = notification.WardId }), token);
        }, ct);

    public Task Handle(DischargeOrderedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(InpatientNotificationHandlers), async token =>
        {
            await _dispatcher.DispatchManyAsync(await DeskUsersAsync(notification.TenantId, includeAdmins: false, token), "DISCHARGE_ORDERED", "Discharge Ordered",
                $"A discharge was ordered for admission {notification.AdmissionNumber}.",
                JsonSerializer.Serialize(new { admissionId = notification.AdmissionId, branchId = notification.BranchId }), token);
        }, ct);

    public Task Handle(InpatientDischargedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(InpatientNotificationHandlers), async token =>
        {
            var metadata = JsonSerializer.Serialize(new { admissionId = notification.AdmissionId });
            await _dispatcher.DispatchManyAsync(notification.RecipientUserIds, "PATIENT_DISCHARGED", "Patient Discharged",
                $"Admission {notification.AdmissionNumber} was discharged.", metadata, token);

            if (notification.SummaryPending)
            {
                await _dispatcher.DispatchAsync(notification.AttendingDoctorUserId, "DISCHARGE_SUMMARY_PENDING", "Discharge Summary Pending",
                    $"Admission {notification.AdmissionNumber} left without a discharge order; please complete the discharge summary.", metadata, token);
            }

            if (notification.NotifyPatient &&
                await _db.Patients.AsNoTracking().Where(p => p.Id == notification.PatientId).Select(p => (Guid?)p.UserId).FirstOrDefaultAsync(token) is { } patientUserId)
            {
                await _dispatcher.DispatchAsync(patientUserId, "PATIENT_DISCHARGED", "You Were Discharged",
                    "Your hospital stay has ended. Your discharge summary is in the app.", metadata, token);
            }
        }, ct);

    public Task Handle(EarlyWarningEscalatedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(InpatientNotificationHandlers), token =>
            _dispatcher.DispatchManyAsync(notification.RecipientUserIds, "EWS_ESCALATION", "Early Warning Alert",
                $"Admission {notification.AdmissionNumber} needs a clinical review ({notification.Band} band).",
                JsonSerializer.Serialize(new { alertId = notification.AlertId, admissionId = notification.AdmissionId, wardId = notification.WardId }), token), ct);

    public Task Handle(HandoverPendingIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(InpatientNotificationHandlers), token =>
            _dispatcher.DispatchAsync(notification.ReceivingNurseUserId, "HANDOVER_PENDING_ACK", "Handover Waiting",
                "A shift handover is waiting for your acknowledgment.",
                JsonSerializer.Serialize(new { handoverSessionId = notification.HandoverSessionId, wardId = notification.WardId }), token), ct);

    public Task Handle(MedicationDuplicateFlaggedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(InpatientNotificationHandlers), token =>
            _dispatcher.DispatchManyAsync(notification.RecipientUserIds, "MEDICATION_DUPLICATE_FLAGGED", "Medication Record Needs Review",
                $"A medication record of admission {notification.AdmissionNumber} needs review.",
                JsonSerializer.Serialize(new { flagId = notification.FlagId, admissionId = notification.AdmissionId, wardId = notification.WardId }), token), ct);

    private Task<List<Guid>> DeskUsersAsync(Guid tenantId, bool includeAdmins, CancellationToken ct)
        => _db.Users.AsNoTracking()
            .Where(u => u.IsActive && u.TenantId == tenantId && (u.Role == UserRole.Reception || (includeAdmins && u.Role == UserRole.TenantAdmin)))
            .Select(u => u.Id)
            .ToListAsync(ct);
}
