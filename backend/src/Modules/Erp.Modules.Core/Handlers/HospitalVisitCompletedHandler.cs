using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

public sealed class HospitalVisitCompletedHandler : INotificationHandler<HospitalVisitCompletedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public HospitalVisitCompletedHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(HospitalVisitCompletedIntegrationEvent notification, CancellationToken cancellationToken)
        => _db.HandleOnceAsync(notification, nameof(HospitalVisitCompletedHandler), token => HandleHospitalVisitCompletedIntegrationEventAsync(notification, token), cancellationToken);

    private async Task HandleHospitalVisitCompletedIntegrationEventAsync(HospitalVisitCompletedIntegrationEvent notification, CancellationToken cancellationToken)
    {
        await ClinicalSummaryLock.AcquireAsync(_db, notification.PatientId, cancellationToken);
        var summary = await _db.PatientClinicalSummaries
            .FirstOrDefaultAsync(s => s.PatientId == notification.PatientId && !s.IsDeleted, cancellationToken);

        if (summary is null)
        {
            summary = PatientClinicalSummary.Create(notification.PatientId);
            _db.PatientClinicalSummaries.Add(summary);
        }

        ClinicalSummaryJsonHelper.TryDeserializeArray(notification.PrescribedMedicationsJson, out var medsPayload);

        var updatedMedicationsJson = ClinicalSummaryJsonHelper.AppendEntry(
            summary.ActiveMedicationsJson,
            new
            {
                notification.VisitId,
                notification.BookingId,
                notification.HospitalCenterId,
                notification.HospitalName,
                notification.DoctorUserId,
                notification.DoctorName,
                notification.Specialty,
                notification.VisitDateUtc,
                notification.Diagnosis,
                notification.PrescriptionNumber,
                Medications = medsPayload,
                notification.IssuedAtUtc,
                SourceTenantId = notification.TenantId
            });

        summary.Update(
            summary.AllergiesJson,
            summary.ChronicConditionsJson,
            updatedMedicationsJson,
            summary.ActiveHerbalPrescriptionsJson,
            summary.MajorSurgeriesJson);

        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class HospitalPrescriptionChangedHandler : INotificationHandler<HospitalPrescriptionChangedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public HospitalPrescriptionChangedHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(HospitalPrescriptionChangedIntegrationEvent notification, CancellationToken cancellationToken)
        => _db.HandleOnceAsync(notification, nameof(HospitalPrescriptionChangedHandler), token => ReplaceVisitMedicationsAsync(notification, token), cancellationToken);

    // The visit's entry is written by HospitalVisitCompletedHandler from an earlier outbox message. No matching entry means
    // the patient rewrote the list, or (rarely) the completion message is still waiting for a retry; both end as a no-op.
    private async Task ReplaceVisitMedicationsAsync(HospitalPrescriptionChangedIntegrationEvent notification, CancellationToken cancellationToken)
    {
        await ClinicalSummaryLock.AcquireAsync(_db, notification.PatientId, cancellationToken);
        var summary = await _db.PatientClinicalSummaries
            .FirstOrDefaultAsync(s => s.PatientId == notification.PatientId && !s.IsDeleted, cancellationToken);
        if (summary is null)
            return;

        var updated = ClinicalSummaryJsonHelper.ReplaceVisitMedications(summary.ActiveMedicationsJson, notification.VisitId, notification.PrescribedMedicationsJson, notification.TenantId);
        if (updated is null)
            return;

        summary.Update(
            summary.AllergiesJson,
            summary.ChronicConditionsJson,
            updated,
            summary.ActiveHerbalPrescriptionsJson,
            summary.MajorSurgeriesJson);

        await _db.SaveChangesAsync(cancellationToken);
    }
}
