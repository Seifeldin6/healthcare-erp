using Erp.SharedKernel.Entities;

namespace Erp.Modules.Inpatient.Entities;

// One census day of an admission: the bed occupied at the tenant's census instant of that local day. The id is the
// ChargeItemId of the stay item, so a re-run or a missed night never charges a day twice (unique admission and day).
public class StayChargeDay
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public DateOnly StayDate { get; private set; }
    public string RoomTypeCode { get; private set; } = string.Empty;
    public Guid BedId { get; private set; }
    public Guid WardId { get; private set; }
    public DateTimeOffset CensusAtUtc { get; private set; }
    public bool IsMinimumDay { get; private set; }
    public decimal UnitPrice { get; private set; }
    public string PriceSource { get; private set; } = string.Empty;
    public Guid? PriceListItemId { get; private set; }
    public DateTimeOffset? VoidedAtUtc { get; private set; }

    private StayChargeDay() { }

    public static StayChargeDay Create(Guid tenantId, Guid admissionId, DateOnly stayDate, BedStay stay, DateTimeOffset censusAtUtc, bool isMinimumDay, decimal unitPrice, string priceSource, Guid? priceListItemId)
        => new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AdmissionId = admissionId,
            StayDate = stayDate,
            RoomTypeCode = stay.RoomTypeCode,
            BedId = stay.BedId,
            WardId = stay.WardId,
            CensusAtUtc = censusAtUtc,
            IsMinimumDay = isMinimumDay,
            UnitPrice = unitPrice,
            PriceSource = priceSource,
            PriceListItemId = priceListItemId
        };

    public void Void(DateTimeOffset now) => VoidedAtUtc ??= now;
}

// Desk deposit, append-only. ReceiptSequence is gapless per branch (drawn in the deposit's transaction); an offline
// deposit keeps the device's provisional reference next to the final number.
public class AdmissionDeposit : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid PatientId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DepositMethod Method { get; private set; }
    public long ReceiptSequence { get; private set; }
    public string ReceiptNumber { get; private set; } = string.Empty;
    public string? ProvisionalReceiptReference { get; private set; }
    public Guid? CashDrawerShiftId { get; private set; }
    public Guid ReceivedByUserId { get; private set; }
    public DateTimeOffset ReceivedAtUtc { get; private set; }

    private AdmissionDeposit() { }

    public static AdmissionDeposit Record(
        Guid? id, Admission admission, decimal amount, string currency, DepositMethod method, long receiptSequence,
        string? provisionalReceiptReference, Guid? cashDrawerShiftId, Guid byUserId, DateTimeOffset now)
        => new()
        {
            CashDrawerShiftId = cashDrawerShiftId,
            Id = id ?? Guid.NewGuid(),
            TenantId = admission.TenantId,
            BranchId = admission.BranchId,
            AdmissionId = admission.Id,
            PatientId = admission.PatientId,
            Amount = amount,
            Currency = currency,
            Method = method,
            ReceiptSequence = receiptSequence,
            ReceiptNumber = $"DEP-{receiptSequence:D8}",
            ProvisionalReceiptReference = string.IsNullOrWhiteSpace(provisionalReceiptReference) ? null : provisionalReceiptReference.Trim(),
            ReceivedByUserId = byUserId,
            ReceivedAtUtc = now,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = byUserId.ToString(),
            UpdatedBy = byUserId.ToString()
        };
}

public class AdmissionDepositRefund : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid PatientId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DepositMethod Method { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid? CashDrawerShiftId { get; private set; }
    public Guid RefundedByUserId { get; private set; }
    public DateTimeOffset RefundedAtUtc { get; private set; }

    private AdmissionDepositRefund() { }

    public static AdmissionDepositRefund Record(
        Guid? id, Admission admission, decimal amount, string currency, DepositMethod method, string reason, Guid? cashDrawerShiftId, Guid byUserId, DateTimeOffset now)
        => new()
        {
            CashDrawerShiftId = cashDrawerShiftId,
            Id = id ?? Guid.NewGuid(),
            TenantId = admission.TenantId,
            BranchId = admission.BranchId,
            AdmissionId = admission.Id,
            PatientId = admission.PatientId,
            Amount = amount,
            Currency = currency,
            Method = method,
            Reason = reason.Trim(),
            RefundedByUserId = byUserId,
            RefundedAtUtc = now,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = byUserId.ToString(),
            UpdatedBy = byUserId.ToString()
        };
}

// Per-branch counters of admission numbers and deposit receipt numbers. The counter row is upserted inside the
// admission's or deposit's transaction and stays locked until it ends, so numbers follow commit order without gaps.
public class AdmissionCounter
{
    public Guid BranchId { get; private set; }
    public long LastNumber { get; private set; }
}

public class DepositReceiptCounter
{
    public Guid BranchId { get; private set; }
    public long LastNumber { get; private set; }
}
