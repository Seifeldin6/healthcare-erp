using Erp.Modules.Accounting.Entities;

namespace Erp.Modules.Accounting.Endpoints;

// Id is an optional client-generated id (offline back office); an existing id is 409 DUPLICATE_RESOURCE. Code, service
// type and the examination qualifiers (doctor, department) never change after creation.
public sealed record CreateBillableServiceRequest(
    string ServiceType,
    string Code,
    string Name,
    BillingUnit Unit,
    string? NameAr = null,
    Guid? DoctorUserId = null,
    Guid? DepartmentId = null,
    string? TaxCategory = null,
    Guid? Id = null);

public sealed record UpdateBillableServiceRequest(
    string Name,
    BillingUnit Unit,
    bool IsActive,
    string? NameAr = null,
    string? TaxCategory = null);

public sealed record BillableServiceResponse(
    Guid Id,
    string ServiceType,
    string Code,
    string Name,
    string? NameAr,
    string Unit,
    Guid? DoctorUserId,
    Guid? DepartmentId,
    string? TaxCategory,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreatePayerRequest(string Name, PayerType PayerType, Guid? Id = null);

public sealed record UpdatePayerRequest(string Name, PayerType PayerType, bool IsActive);

public sealed record PayerResponse(Guid Id, string Name, string PayerType, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

// IsDefault true makes the new list the default of its scope (tenant, kind, payer, branch) and clears the previous one.
public sealed record CreatePriceListRequest(
    string Name,
    PriceListKind Kind,
    Guid? PayerId = null,
    Guid? BranchId = null,
    bool IsDefault = false,
    Guid? Id = null);

public sealed record ArchivePriceListRequest(string Reason);

public sealed record SetPriceRequest(decimal UnitPrice, string? Reason = null);

public sealed record PriceListResponse(
    Guid Id,
    string Name,
    string Kind,
    Guid? PayerId,
    Guid? BranchId,
    string Currency,
    bool IsDefault,
    string Status,
    DateTimeOffset? ArchivedAtUtc,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record PriceListItemResponse(
    Guid Id,
    Guid PriceListId,
    Guid BillableServiceId,
    string ServiceType,
    string Code,
    string Name,
    string Unit,
    decimal UnitPrice,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset? ValidToUtc,
    Guid ChangedByUserId,
    string? ChangeReason);

public sealed record PriceListDetailResponse(PriceListResponse PriceList, DateTimeOffset AtUtc, IReadOnlyList<PriceListItemResponse> Items);

// ServiceCode and Description are null on procedure and medication lines shown to the front desk (clinical names).
public sealed record ChargeLineResponse(
    Guid ChargeItemId,
    string EncounterType,
    Guid EncounterId,
    Guid BranchId,
    string ServiceType,
    string? ServiceCode,
    string? Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal? ListUnitPrice,
    decimal Amount,
    string Currency,
    string? PriceSource,
    string PaymentMethod,
    string SettlementStatus,
    string Status,
    DateTimeOffset RenderedAtUtc,
    string? VoidReasonCode,
    DateTimeOffset? VoidedAtUtc);

// Itemized false: the group is a subtotal without lines (procedures and medicines for the front desk).
public sealed record RunningBillGroup(
    string ServiceType,
    bool Itemized,
    int Count,
    decimal Quantity,
    decimal Total,
    IReadOnlyList<ChargeLineResponse>? Lines);

// Totals count active items only. Balance = items billed on account - deposits + deposit refunds; items already paid at
// the point of service (outpatient visits) are listed and totalled but owe nothing.
public sealed record RunningBillResponse(
    string EncounterType,
    Guid EncounterId,
    Guid PatientId,
    string Currency,
    IReadOnlyList<RunningBillGroup> Groups,
    decimal ChargesTotal,
    decimal PaidAtPointOfServiceTotal,
    decimal OnAccountTotal,
    decimal DepositsTotal,
    decimal DepositRefundsTotal,
    decimal Balance,
    int UnpricedCount,
    int VoidedCount);

public sealed record BillableServiceSyncDto(
    string ServiceType,
    string Code,
    string Name,
    string? NameAr,
    string Unit,
    Guid? DoctorUserId,
    Guid? DepartmentId,
    bool IsActive);

public sealed record PriceListSyncDto(
    string Name,
    string Kind,
    Guid? PayerId,
    Guid? BranchId,
    string Currency,
    bool IsDefault,
    string Status);

public sealed record PriceListItemSyncDto(
    Guid PriceListId,
    Guid BillableServiceId,
    decimal UnitPrice,
    DateTimeOffset ValidFromUtc,
    DateTimeOffset? ValidToUtc);
