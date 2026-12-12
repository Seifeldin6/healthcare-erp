using Erp.SharedKernel.Events;

namespace Erp.SharedKernel.Billing;

public static class ChargePriceSources
{
    public const string PriceList = "PriceList";
    public const string SlotFee = "SlotFee";
    public const string Override = "Override";
    public const string Free = "Free";
    public const string Unpriced = "Unpriced";

    public static readonly IReadOnlyList<string> All = [PriceList, SlotFee, Override, Free, Unpriced];
}

public static class ChargeSettlementStatuses
{
    public const string PaidAtPointOfService = "PaidAtPointOfService";
    public const string OnAccount = "OnAccount";

    public static readonly IReadOnlyList<string> All = [PaidAtPointOfService, OnAccount];
}

public static class EncounterTypes
{
    public const string Outpatient = "Outpatient";
    public const string Inpatient = "Inpatient";

    public static readonly IReadOnlyList<string> All = [Outpatient, Inpatient];
}

public static class ServiceUnitTypes
{
    public const string Department = "Department";
    public const string Ward = "Ward";
}

public static class ChargeVoidReasons
{
    public const string Refunded = "Refunded";
    public const string Cancelled = "Cancelled";
    public const string Corrected = "Corrected";
}

// The item a consumer stores, with the version 1 defaults applied (Architecture 10.11).
public sealed record NormalizedChargeItem(
    Guid ChargeItemId,
    int ContractVersion,
    string ServiceType,
    string? ServiceCode,
    string? Description,
    string SourceModule,
    Guid SourceEntityId,
    string EncounterType,
    Guid EncounterId,
    Guid PatientId,
    Guid TenantId,
    Guid BranchId,
    string? ServiceUnitType,
    Guid? ServiceUnitId,
    Guid? OrderedByUserId,
    Guid? PerformedByUserId,
    string? CaseSource,
    Guid? PayerId,
    decimal Quantity,
    decimal UnitPrice,
    decimal? ListUnitPrice,
    decimal Amount,
    string Currency,
    string? PriceSource,
    Guid? PriceListItemId,
    string PaymentMethod,
    string SettlementStatus,
    DateTimeOffset RenderedAtUtc);

public static class ChargeableServiceContract
{
    public const int CurrentVersion = 2;

    // Version 1 messages carry no item id, encounter, quantity, price source or settlement: the item id and the encounter
    // are the source record (every version 1 publisher was an outpatient booking), quantity 1 at the line price, paid at
    // the point of service, price source unknown (null).
    public static NormalizedChargeItem Normalize(ChargeableServiceRenderedIntegrationEvent e)
    {
        var quantity = e.Quantity is { } q && q > 0 ? q : 1m;
        var unitPrice = e.UnitPrice ?? (quantity == 1m ? e.Price : decimal.Round(e.Price / quantity, 2));
        return new NormalizedChargeItem(
            e.ChargeItemId ?? e.SourceEntityId,
            Math.Max(1, e.ContractVersion),
            e.ServiceType,
            e.ServiceCode,
            e.Description,
            e.SourceModule,
            e.SourceEntityId,
            e.EncounterType ?? EncounterTypes.Outpatient,
            e.EncounterId ?? e.SourceEntityId,
            e.PatientId,
            e.TenantId,
            e.BranchId,
            e.ServiceUnitType,
            e.ServiceUnitId,
            e.OrderedByUserId,
            e.PerformedByUserId,
            e.CaseSource,
            e.PayerId,
            quantity,
            unitPrice,
            e.ListUnitPrice,
            e.Price,
            e.Currency,
            e.PriceSource,
            e.PriceListItemId,
            e.PaymentMethod,
            e.SettlementStatus ?? ChargeSettlementStatuses.PaidAtPointOfService,
            e.RenderedAtUtc);
    }
}
