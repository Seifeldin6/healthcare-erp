using System.Text.Json;
using Erp.SharedKernel.Constants;

namespace Erp.Modules.Core.Services;

// The legacy enabledModulesJson field of POST /api/admin/tenants: a JSON array of module names, turned into the new
// tenant's subscription module rows. Only built modules are accepted and Core is always included (never a row).
public static class TenantModules
{
    public static readonly IReadOnlyList<string> Known = [ModuleNames.Core, ModuleNames.Consultations, ModuleNames.HospitalBookings, ModuleNames.Inpatient];

    public static bool TryParse(string? json, out IReadOnlyList<string> modules)
    {
        modules = [];
        if (string.IsNullOrWhiteSpace(json))
            return false;

        string[]? names;
        try
        {
            names = JsonSerializer.Deserialize<string[]>(json);
        }
        catch (JsonException)
        {
            return false;
        }

        if (names is null || names.Length == 0)
            return false;

        var normalized = new List<string> { ModuleNames.Core };
        foreach (var name in names)
        {
            var known = Known.FirstOrDefault(k => string.Equals(k, name?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (known is null)
                return false;
            if (!normalized.Contains(known))
                normalized.Add(known);
        }

        modules = normalized;
        return true;
    }

    // The sellable modules named in the JSON (Core removed), or HospitalBookings when none were given.
    public static IReadOnlyList<string> SellableOrDefault(string? json)
        => (TryParse(json, out var modules) ? modules : [ModuleNames.Core, ModuleNames.HospitalBookings])
            .Where(m => m != ModuleNames.Core)
            .ToList();
}
