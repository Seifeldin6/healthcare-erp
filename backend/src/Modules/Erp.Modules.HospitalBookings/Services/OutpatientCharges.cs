using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;

namespace Erp.Modules.HospitalBookings.Services;

// Where the fee of an outpatient booking came from, for the version 2 chargeable item (Architecture section 10.11).
internal sealed record OutpatientPricing(string PriceSource, string? ServiceCode, string? ServiceName, decimal? ListUnitPrice, Guid? PriceListItemId)
{
    public static readonly OutpatientPricing Unpriced = new(ChargePriceSources.Unpriced, null, null, null, null);

    public static OutpatientPricing ForSlot(PractitionerScheduleSlot slot)
        => slot.FeePriceListItemId is { } itemId
            ? new(ChargePriceSources.PriceList, slot.FeeServiceCode, slot.FeeServiceName, null, itemId)
            : new(ChargePriceSources.SlotFee, null, null, null, null);

    public static OutpatientPricing FromQuote(PriceQuote quote)
        => new(ChargePriceSources.PriceList, quote.Code, quote.Name, null, quote.PriceListItemId);

    // A free follow-up or a fee typed at the desk keeps the service it prices and records the listed price it replaced.
    public OutpatientPricing AsFree(decimal? listedFee) => this with { PriceSource = ChargePriceSources.Free, ListUnitPrice = listedFee, PriceListItemId = null };

    public OutpatientPricing AsOverride(decimal? listedFee) => this with { PriceSource = ChargePriceSources.Override, ListUnitPrice = listedFee, PriceListItemId = null };
}

internal static class OutpatientCharges
{
    public const string DefaultDescription = "Outpatient examination";

    // The booking id is the item id, so a redelivered or republished item for the same booking is stored once.
    public static ChargeableServiceRenderedIntegrationEvent Rendered(HospitalBooking booking, Guid tenantId, DateTimeOffset renderedAtUtc, OutpatientPricing pricing)
        => new(
            ChargeableServiceTypes.OutpatientExamination,
            ModuleNames.HospitalBookings,
            booking.Id,
            booking.PatientId,
            tenantId,
            booking.HospitalCenterId,
            booking.DoctorUserId,
            booking.PaidAmount,
            booking.Currency,
            booking.PaymentMethod.ToString(),
            renderedAtUtc,
            ContractVersion: ChargeableServiceContract.CurrentVersion,
            ChargeItemId: booking.Id,
            ServiceCode: pricing.ServiceCode,
            Description: pricing.ServiceName ?? DefaultDescription,
            EncounterType: EncounterTypes.Outpatient,
            EncounterId: booking.Id,
            ServiceUnitType: ServiceUnitTypes.Department,
            ServiceUnitId: booking.DepartmentId,
            Quantity: 1m,
            UnitPrice: booking.PaidAmount,
            ListUnitPrice: pricing.ListUnitPrice is { } listed && listed != booking.PaidAmount ? listed : null,
            PriceSource: pricing.PriceSource,
            PriceListItemId: pricing.PriceListItemId,
            SettlementStatus: ChargeSettlementStatuses.PaidAtPointOfService);

    // Published when the booking's payment is refunded (at the desk or through the gateway); the item stays on record as voided.
    public static ChargeableServiceVoidedIntegrationEvent Refunded(Guid bookingId, Guid tenantId, Guid? byUserId, DateTimeOffset atUtc)
        => new(bookingId, ModuleNames.HospitalBookings, tenantId, ChargeVoidReasons.Refunded, byUserId, atUtc);
}
