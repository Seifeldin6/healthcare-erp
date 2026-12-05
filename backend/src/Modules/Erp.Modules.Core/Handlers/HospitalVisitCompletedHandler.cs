using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Events;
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

    public async Task Handle(HospitalVisitCompletedIntegrationEvent notification, CancellationToken cancellationToken)
    {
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
                notification.IssuedAtUtc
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
