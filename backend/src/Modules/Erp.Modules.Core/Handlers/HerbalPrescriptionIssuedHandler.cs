using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Events;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

public sealed class HerbalPrescriptionIssuedHandler : INotificationHandler<HerbalPrescriptionIssuedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public HerbalPrescriptionIssuedHandler(CoreDbContext db)
    {
        _db = db;
    }

    public async Task Handle(HerbalPrescriptionIssuedIntegrationEvent notification, CancellationToken cancellationToken)
    {
        var summary = await _db.PatientClinicalSummaries
            .FirstOrDefaultAsync(s => s.PatientId == notification.PatientId && !s.IsDeleted, cancellationToken);

        if (summary is null)
        {
            summary = PatientClinicalSummary.Create(notification.PatientId);
            _db.PatientClinicalSummaries.Add(summary);
        }

        var updatedHerbalJson = summary.ActiveHerbalPrescriptionsJson;
        if (TryDeserializeArray(notification.PrescribedHerbsJson, out var herbsPayload) && herbsPayload.Count > 0)
        {
            updatedHerbalJson = AppendPrescriptionEntry(
                updatedHerbalJson,
                new
                {
                    notification.PrescriptionId,
                    notification.ConsultationId,
                    notification.PharmacistProfileId,
                    notification.PrescriptionNumber,
                    Herbs = herbsPayload,
                    notification.IssuedAtUtc
                });
        }

        var updatedMedicationsJson = summary.ActiveMedicationsJson;
        if (TryDeserializeArray(notification.PrescribedMedicationsJson, out var medsPayload) && medsPayload.Count > 0)
        {
            updatedMedicationsJson = AppendPrescriptionEntry(
                updatedMedicationsJson,
                new
                {
                    notification.PrescriptionId,
                    notification.ConsultationId,
                    notification.PharmacistProfileId,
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

    private static bool TryDeserializeArray(string? json, out List<object> items)
    {
        items = [];
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return false;

            foreach (var element in doc.RootElement.EnumerateArray())
            {
                var item = JsonSerializer.Deserialize<object>(element.GetRawText());
                if (item is not null)
                    items.Add(item);
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string AppendPrescriptionEntry(string existingJson, object newEntry)
    {
        TryDeserializeArray(existingJson, out var list);
        list.Add(newEntry);
        return JsonSerializer.Serialize(list);
    }
}
