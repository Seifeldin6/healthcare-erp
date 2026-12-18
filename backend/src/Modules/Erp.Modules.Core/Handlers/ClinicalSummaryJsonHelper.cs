using System.Text.Json;
using System.Text.Json.Nodes;

namespace Erp.Modules.Core.Handlers;

internal static class ClinicalSummaryJsonHelper
{
    public static bool TryDeserializeArray(string? json, out List<object> items)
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

    public static string AppendEntry(string existingJson, object newEntry)
    {
        TryDeserializeArray(existingJson, out var list);
        list.Add(newEntry);
        return JsonSerializer.Serialize(list);
    }

    // Replaces the Medications of every entry whose VisitId matches (and fills a missing SourceTenantId); returns null
    // when no entry matched.
    public static string? ReplaceVisitMedications(string existingJson, Guid visitId, string medicationsJson, Guid? sourceTenantId = null)
    {
        JsonArray? entries;
        try
        {
            entries = JsonNode.Parse(existingJson) as JsonArray;
        }
        catch (JsonException)
        {
            return null;
        }

        if (entries is null)
            return null;

        var replaced = false;
        foreach (var entry in entries.OfType<JsonObject>())
        {
            if (entry["VisitId"] is JsonValue value && value.TryGetValue<string>(out var raw) && Guid.TryParse(raw, out var id) && id == visitId)
            {
                entry["Medications"] = JsonNode.Parse(medicationsJson);
                if (sourceTenantId is { } tenantId && entry["SourceTenantId"] is null)
                    entry["SourceTenantId"] = tenantId.ToString();
                replaced = true;
            }
        }

        return replaced ? entries.ToJsonString() : null;
    }
}
