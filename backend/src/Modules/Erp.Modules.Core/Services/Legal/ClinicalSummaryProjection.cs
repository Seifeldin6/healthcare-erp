using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Erp.Modules.Core.Services.Legal;

// Filters the medication lists of the clinical summary per viewer. Entries are classified by their markers:
// - an entry with VisitId was copied from a hospital visit; SourceTenantId names the recording tenant (missing on entries
//   written before it existed, which then count as another tenant's);
// - an entry with PrescriptionId or ConsultationId came from a consultation (another provider);
// - anything else (plain text or the patient's own objects) was entered by the patient.
public static class ClinicalSummaryProjection
{
    private static readonly string[] MedicationFields = ["Medications", "Herbs", "IssuedAtUtc"];
    private static readonly JsonSerializerOptions Output = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // Treating hospital clinician: patient-entered entries and the caller tenant's own entries always; entries from other
    // providers only while the patient's history-sharing consent is active.
    public static (string Json, bool IncludedOtherProviders, bool HidOtherProviders) ForTreatingClinician(string json, Guid callerTenantId, bool historySharing)
    {
        if (Parse(json) is not { } entries)
            return (json, false, false);

        var result = new JsonArray();
        var included = false;
        var hidden = false;
        foreach (var entry in entries)
        {
            var source = Classify(entry, callerTenantId);
            if (source == Source.OtherProvider)
            {
                if (!historySharing)
                {
                    hidden = true;
                    continue;
                }

                included = true;
            }

            result.Add(entry?.DeepClone());
        }

        return (result.ToJsonString(Output), included, hidden);
    }

    // Consultant brief: the medications themselves, without the hospital, doctor, diagnosis or prescription context.
    public static string ForConsultantBrief(string json)
    {
        if (Parse(json) is not { } entries)
            return json;

        var result = new JsonArray();
        foreach (var entry in entries)
        {
            if (entry is JsonObject obj && Classify(obj, Guid.Empty) != Source.Patient)
            {
                var brief = new JsonObject();
                foreach (var field in MedicationFields)
                {
                    if (obj[field] is { } value)
                        brief[field] = value.DeepClone();
                }

                result.Add(brief);
                continue;
            }

            result.Add(entry?.DeepClone());
        }

        return result.ToJsonString(Output);
    }

    private enum Source
    {
        Patient,
        OwnTenant,
        OtherProvider
    }

    private static Source Classify(JsonNode? entry, Guid callerTenantId)
    {
        if (entry is not JsonObject obj)
            return Source.Patient;

        if (obj.ContainsKey("VisitId"))
        {
            return obj["SourceTenantId"] is JsonValue value &&
                   value.TryGetValue<string>(out var raw) &&
                   Guid.TryParse(raw, out var tenantId) &&
                   tenantId == callerTenantId && callerTenantId != Guid.Empty
                ? Source.OwnTenant
                : Source.OtherProvider;
        }

        return obj.ContainsKey("PrescriptionId") || obj.ContainsKey("ConsultationId") ? Source.OtherProvider : Source.Patient;
    }

    private static JsonArray? Parse(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonArray;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
