using System.Text.Json;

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
}
