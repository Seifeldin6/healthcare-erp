using Erp.SharedKernel.Billing;

namespace Erp.Modules.Accounting.Entities;

// Projection of ChargeableServiceRenderedIntegrationEvent: one row per ChargeItemId for ever. The only change a row ever
// gets is a void; amounts and prices stay as published.
public class ChargeItem
{
    public Guid Id { get; private set; }
    public int ContractVersion { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public string EncounterType { get; private set; } = string.Empty;
    public Guid EncounterId { get; private set; }
    public string ServiceType { get; private set; } = string.Empty;
    public string? ServiceCode { get; private set; }
    public string? Description { get; private set; }
    public string SourceModule { get; private set; } = string.Empty;
    public Guid SourceEntityId { get; private set; }
    public string? ServiceUnitType { get; private set; }
    public Guid? ServiceUnitId { get; private set; }
    public Guid? OrderedByUserId { get; private set; }
    public Guid? PerformedByUserId { get; private set; }
    public string? CaseSource { get; private set; }
    public Guid? PayerId { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal? ListUnitPrice { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string? PriceSource { get; private set; }
    public Guid? PriceListItemId { get; private set; }
    public string PaymentMethod { get; private set; } = string.Empty;
    public string SettlementStatus { get; private set; } = string.Empty;
    public DateTimeOffset RenderedAtUtc { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }
    public Guid SourceEventId { get; private set; }
    public ChargeItemStatus Status { get; private set; } = ChargeItemStatus.Active;
    public string? VoidReasonCode { get; private set; }
    public Guid? VoidedByUserId { get; private set; }
    public DateTimeOffset? VoidedAtUtc { get; private set; }

    private ChargeItem() { }

    public static ChargeItem FromEvent(NormalizedChargeItem item, Guid sourceEventId, DateTimeOffset recordedAtUtc)
        => new()
        {
            Id = item.ChargeItemId,
            ContractVersion = item.ContractVersion,
            TenantId = item.TenantId,
            BranchId = item.BranchId,
            PatientId = item.PatientId,
            EncounterType = item.EncounterType,
            EncounterId = item.EncounterId,
            ServiceType = item.ServiceType,
            ServiceCode = item.ServiceCode,
            Description = item.Description,
            SourceModule = item.SourceModule,
            SourceEntityId = item.SourceEntityId,
            ServiceUnitType = item.ServiceUnitType,
            ServiceUnitId = item.ServiceUnitId,
            OrderedByUserId = item.OrderedByUserId,
            PerformedByUserId = item.PerformedByUserId,
            CaseSource = item.CaseSource,
            PayerId = item.PayerId,
            Quantity = item.Quantity,
            UnitPrice = item.UnitPrice,
            ListUnitPrice = item.ListUnitPrice,
            Amount = item.Amount,
            Currency = item.Currency,
            PriceSource = item.PriceSource,
            PriceListItemId = item.PriceListItemId,
            PaymentMethod = item.PaymentMethod,
            SettlementStatus = item.SettlementStatus,
            RenderedAtUtc = item.RenderedAtUtc,
            RecordedAtUtc = recordedAtUtc,
            SourceEventId = sourceEventId,
            Status = ChargeItemStatus.Active
        };

    // Idempotent: a voided item stays voided with its first reason and time.
    public void Void(string reasonCode, Guid? byUserId, DateTimeOffset voidedAtUtc)
    {
        if (Status == ChargeItemStatus.Voided)
            return;
        Status = ChargeItemStatus.Voided;
        VoidReasonCode = reasonCode;
        VoidedByUserId = byUserId;
        VoidedAtUtc = voidedAtUtc;
    }
}

// A void as received, kept so that a void delivered before its item is applied when the item arrives.
public class ChargeItemVoid
{
    public Guid ChargeItemId { get; private set; }
    public Guid TenantId { get; private set; }
    public string SourceModule { get; private set; } = string.Empty;
    public string ReasonCode { get; private set; } = string.Empty;
    public Guid? VoidedByUserId { get; private set; }
    public DateTimeOffset VoidedAtUtc { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }

    private ChargeItemVoid() { }

    public static ChargeItemVoid Create(Guid chargeItemId, Guid tenantId, string sourceModule, string reasonCode, Guid? byUserId, DateTimeOffset voidedAtUtc, DateTimeOffset recordedAtUtc)
        => new()
        {
            ChargeItemId = chargeItemId,
            TenantId = tenantId,
            SourceModule = sourceModule,
            ReasonCode = reasonCode,
            VoidedByUserId = byUserId,
            VoidedAtUtc = voidedAtUtc,
            RecordedAtUtc = recordedAtUtc
        };
}

// Deposits and deposit refunds per encounter. Inpatient (task 17) publishes them; the running bill already reads them.
public class PatientAccountEntry
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PatientId { get; private set; }
    public string EncounterType { get; private set; } = string.Empty;
    public Guid EncounterId { get; private set; }
    public AccountEntryType EntryType { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string? Method { get; private set; }
    public string? ReceiptNumber { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }

    private PatientAccountEntry() { }

    public static PatientAccountEntry Create(
        Guid id, Guid tenantId, Guid patientId, string encounterType, Guid encounterId, AccountEntryType entryType,
        decimal amount, string currency, string? method, string? receiptNumber, DateTimeOffset occurredAtUtc, DateTimeOffset recordedAtUtc)
        => new()
        {
            Id = id,
            TenantId = tenantId,
            PatientId = patientId,
            EncounterType = encounterType,
            EncounterId = encounterId,
            EntryType = entryType,
            Amount = amount,
            Currency = currency,
            Method = method,
            ReceiptNumber = receiptNumber,
            OccurredAtUtc = occurredAtUtc,
            RecordedAtUtc = recordedAtUtc
        };
}
