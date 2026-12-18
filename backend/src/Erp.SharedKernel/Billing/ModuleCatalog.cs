using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;

namespace Erp.SharedKernel.Billing;

public sealed record ModuleDefinition(
    string Name,
    IReadOnlyList<string> Requires,
    IReadOnlyList<TenantType> AllowedTenantTypes,
    bool IsBuilt);

// Every module sold to tenants. Core is always included and never priced; PharmacyMarketplace is not a tenant module.
public static class ModuleCatalog
{
    private static readonly TenantType[] Providers = [TenantType.Hospital, TenantType.Clinic];
    private static readonly TenantType[] HospitalsOnly = [TenantType.Hospital];
    private static readonly TenantType[] AllTenantTypes = [TenantType.Hospital, TenantType.Clinic, TenantType.Pharmacy];

    public static readonly IReadOnlyList<ModuleDefinition> Modules =
    [
        new(ModuleNames.HospitalBookings, [], Providers, IsBuilt: true),
        new(ModuleNames.Consultations, [], Providers, IsBuilt: true),
        new(ModuleNames.Inpatient, [ModuleNames.HospitalBookings], HospitalsOnly, IsBuilt: true),
        new(ModuleNames.Surgery, [ModuleNames.HospitalBookings], HospitalsOnly, IsBuilt: false),
        new(ModuleNames.Pharmacy, [], AllTenantTypes, IsBuilt: false),
        new(ModuleNames.Accounting, [], AllTenantTypes, IsBuilt: false),
        new(ModuleNames.HR, [], AllTenantTypes, IsBuilt: false),
        new(ModuleNames.Laboratory, [], Providers, IsBuilt: false)
    ];

    private static readonly Dictionary<string, ModuleDefinition> ByName =
        Modules.ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);

    public static ModuleDefinition? Find(string? name)
        => string.IsNullOrWhiteSpace(name) ? null : ByName.GetValueOrDefault(name.Trim());

    public static bool IsSellable(string? name) => Find(name) is not null;
}
