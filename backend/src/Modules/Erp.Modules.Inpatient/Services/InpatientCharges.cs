using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Inpatient.Services;

// Chargeable items of an admission (rules.md CHARGEABLE SERVICES, contract version 2): one InpatientStay item per census
// day (ChargeItemId = the StayChargeDay id) and one InpatientAdmissionFee item when the tenant's price list has an
// admission fee (ChargeItemId = the admission id). Prices come from the price list with the admission's payer; a day
// without a price is still recorded, as Unpriced at 0, so care is never blocked by a missing price.
public sealed class InpatientCharges
{
    public const string OnAccountPaymentMethod = "OnAccount";

    private readonly IPriceListReader _prices;
    private readonly PaymentOptions _payments;
    private readonly InpatientOptions _options;

    public InpatientCharges(IPriceListReader prices, PaymentOptions payments, IOptions<InpatientOptions> options)
    {
        _prices = prices;
        _payments = payments;
        _options = options.Value;
    }

    // Records the census days of an admission up to `until` that are not recorded yet, and stages one stay item per new
    // day in the outbox. With minimum days (at discharge) the admission is charged at least that many days. The caller
    // holds the admission's census lock and owns the transaction.
    public async Task<IReadOnlyList<StayChargeDay>> RecordStayDaysAsync(
        InpatientDbContext db,
        Admission admission,
        InpatientSettings settings,
        DateTimeOffset until,
        int minimumDays,
        CancellationToken ct)
    {
        var zone = _options.ResolveTimeZone();
        var recorded = await db.StayChargeDays.Where(d => d.AdmissionId == admission.Id).Select(d => d.StayDate).ToListAsync(ct);
        var taken = recorded.ToHashSet();
        var created = new List<StayChargeDay>();

        var firstDay = LocalTime.Today(zone, admission.AdmittedAtUtc);
        var lastDay = LocalTime.Today(zone, until);
        for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
        {
            var census = LocalTime.ToUtc(day, settings.CensusLocalTime, zone);
            if (census < admission.AdmittedAtUtc || census > until || taken.Contains(day))
                continue;
            if (admission.StayAt(census) is not { } stay)
                continue;

            created.Add(await PriceDayAsync(admission, day, stay, census, isMinimumDay: false, ct));
            taken.Add(day);
        }

        var lastStay = admission.Stays.OrderBy(s => s.StartedAtUtc).LastOrDefault();
        for (var day = firstDay; taken.Count < minimumDays && lastStay is not null; day = day.AddDays(1))
        {
            if (taken.Contains(day))
                continue;
            created.Add(await PriceDayAsync(admission, day, lastStay, until, isMinimumDay: true, ct));
            taken.Add(day);
        }

        foreach (var stayDay in created)
        {
            db.StayChargeDays.Add(stayDay);
            db.AddIntegrationEvent(StayItem(admission, stayDay));
        }

        return created;
    }

    public async Task StageAdmissionFeeAsync(InpatientDbContext db, Admission admission, CancellationToken ct)
    {
        var quote = await _prices.GetPriceAsync(
            new PriceQuery(admission.TenantId, admission.BranchId, ChargeableServiceTypes.InpatientAdmissionFee, PayerId: admission.PayerId, AtUtc: admission.AdmittedAtUtc), ct);
        if (quote is null)
            return;

        db.AddIntegrationEvent(new ChargeableServiceRenderedIntegrationEvent(
            ChargeableServiceTypes.InpatientAdmissionFee,
            ModuleNames.Inpatient,
            admission.Id,
            admission.PatientId,
            admission.TenantId,
            admission.BranchId,
            admission.AdmittedByUserId,
            quote.UnitPrice,
            _payments.Currency,
            OnAccountPaymentMethod,
            admission.AdmittedAtUtc,
            ContractVersion: ChargeableServiceContract.CurrentVersion,
            ChargeItemId: admission.Id,
            ServiceCode: quote.Code,
            Description: quote.Name,
            EncounterType: EncounterTypes.Inpatient,
            EncounterId: admission.Id,
            ServiceUnitType: ServiceUnitTypes.Ward,
            ServiceUnitId: admission.CurrentWardId,
            OrderedByUserId: admission.AttendingDoctorUserId,
            PayerId: admission.PayerId,
            Quantity: 1m,
            UnitPrice: quote.UnitPrice,
            ListUnitPrice: quote.UnitPrice,
            PriceSource: ChargePriceSources.PriceList,
            PriceListItemId: quote.PriceListItemId,
            SettlementStatus: ChargeSettlementStatuses.OnAccount));
    }

    // An admission cancelled as made in error leaves no charge: its fee and every recorded stay day are voided.
    public static void StageVoids(InpatientDbContext db, Admission admission, IEnumerable<StayChargeDay> days, Guid byUserId, DateTimeOffset now)
    {
        db.AddIntegrationEvent(new ChargeableServiceVoidedIntegrationEvent(admission.Id, ModuleNames.Inpatient, admission.TenantId, ChargeVoidReasons.Cancelled, byUserId, now));
        foreach (var day in days)
        {
            day.Void(now);
            db.AddIntegrationEvent(new ChargeableServiceVoidedIntegrationEvent(day.Id, ModuleNames.Inpatient, admission.TenantId, ChargeVoidReasons.Cancelled, byUserId, now));
        }
    }

    private async Task<StayChargeDay> PriceDayAsync(Admission admission, DateOnly day, BedStay stay, DateTimeOffset census, bool isMinimumDay, CancellationToken ct)
    {
        var quote = await _prices.GetPriceAsync(
            new PriceQuery(admission.TenantId, admission.BranchId, ChargeableServiceTypes.InpatientStay, stay.RoomTypeCode, PayerId: admission.PayerId, AtUtc: census), ct);
        return StayChargeDay.Create(
            admission.TenantId, admission.Id, day, stay, census, isMinimumDay,
            quote?.UnitPrice ?? 0m,
            quote is null ? ChargePriceSources.Unpriced : ChargePriceSources.PriceList,
            quote?.PriceListItemId);
    }

    private ChargeableServiceRenderedIntegrationEvent StayItem(Admission admission, StayChargeDay day)
        => new(
            ChargeableServiceTypes.InpatientStay,
            ModuleNames.Inpatient,
            day.Id,
            admission.PatientId,
            admission.TenantId,
            admission.BranchId,
            null,
            day.UnitPrice,
            _payments.Currency,
            OnAccountPaymentMethod,
            day.CensusAtUtc,
            ContractVersion: ChargeableServiceContract.CurrentVersion,
            ChargeItemId: day.Id,
            ServiceCode: day.RoomTypeCode,
            Description: $"Inpatient stay ({day.RoomTypeCode})",
            EncounterType: EncounterTypes.Inpatient,
            EncounterId: admission.Id,
            ServiceUnitType: ServiceUnitTypes.Ward,
            ServiceUnitId: day.WardId,
            OrderedByUserId: admission.AttendingDoctorUserId,
            PayerId: admission.PayerId,
            Quantity: 1m,
            UnitPrice: day.UnitPrice,
            ListUnitPrice: day.PriceSource == ChargePriceSources.PriceList ? day.UnitPrice : null,
            PriceSource: day.PriceSource,
            PriceListItemId: day.PriceListItemId,
            SettlementStatus: ChargeSettlementStatuses.OnAccount);
}
