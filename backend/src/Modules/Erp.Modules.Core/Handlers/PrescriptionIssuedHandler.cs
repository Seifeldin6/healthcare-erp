using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

public sealed class PrescriptionIssuedHandler : INotificationHandler<PrescriptionIssuedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public PrescriptionIssuedHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(PrescriptionIssuedIntegrationEvent notification, CancellationToken cancellationToken)
        => _db.HandleOnceAsync(notification, nameof(PrescriptionIssuedHandler), token => HandlePrescriptionIssuedIntegrationEventAsync(notification, token), cancellationToken);

    private async Task HandlePrescriptionIssuedIntegrationEventAsync(PrescriptionIssuedIntegrationEvent notification, CancellationToken cancellationToken)
    {
        await ClinicalSummaryLock.AcquireAsync(_db, notification.PatientId, cancellationToken);
        var summary = await _db.PatientClinicalSummaries
            .FirstOrDefaultAsync(s => s.PatientId == notification.PatientId && !s.IsDeleted, cancellationToken);

        if (summary is null)
        {
            summary = PatientClinicalSummary.Create(notification.PatientId);
            _db.PatientClinicalSummaries.Add(summary);
        }

        var updatedHerbalJson = summary.ActiveHerbalPrescriptionsJson;
        if (ClinicalSummaryJsonHelper.TryDeserializeArray(notification.PrescribedHerbsJson, out var herbsPayload) && herbsPayload.Count > 0)
        {
            updatedHerbalJson = ClinicalSummaryJsonHelper.AppendEntry(
                updatedHerbalJson,
                new
                {
                    notification.PrescriptionId,
                    notification.ConsultationId,
                    notification.ConsultantProfileId,
                    notification.PrescriptionNumber,
                    Herbs = herbsPayload,
                    notification.IssuedAtUtc
                });
        }

        var updatedMedicationsJson = summary.ActiveMedicationsJson;
        if (ClinicalSummaryJsonHelper.TryDeserializeArray(notification.PrescribedMedicationsJson, out var medsPayload) && medsPayload.Count > 0)
        {
            updatedMedicationsJson = ClinicalSummaryJsonHelper.AppendEntry(
                updatedMedicationsJson,
                new
                {
                    notification.PrescriptionId,
                    notification.ConsultationId,
                    notification.ConsultantProfileId,
                    notification.PrescriptionNumber,
                    Medications = medsPayload,
                    notification.IssuedAtUtc
                });
        }

        summary.Update(
            summary.AllergiesJson,
            summary.ChronicConditionsJson,
            updatedMedicationsJson,
            updatedHerbalJson,
            summary.MajorSurgeriesJson);

        await _db.SaveChangesAsync(cancellationToken);
    }
}
