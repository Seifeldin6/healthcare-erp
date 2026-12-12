using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// One structured billable item per rendered service (rules.md CHARGEABLE SERVICES), published through the owning module's
// outbox in the transaction that records the service. Version 2 (ContractVersion = 2) adds every parameter after
// RenderedAtUtc; they are optional so version 1 messages still stored in an outbox keep deserializing, and consumers read
// them through ChargeableServiceContract.Normalize, which applies the version 1 defaults. ChargeItemId is the idempotency
// key of the item for ever; a correction or refund is ChargeableServiceVoidedIntegrationEvent, never a negative item.
public sealed record ChargeableServiceRenderedIntegrationEvent(
    string ServiceType,
    string SourceModule,
    Guid SourceEntityId,
    Guid PatientId,
    Guid TenantId,
    Guid BranchId,
    Guid? PerformedByUserId,
    decimal Price,
    string Currency,
    string PaymentMethod,
    DateTimeOffset RenderedAtUtc,
    int ContractVersion = 1,
    Guid? ChargeItemId = null,
    string? ServiceCode = null,
    string? Description = null,
    string? EncounterType = null,
    Guid? EncounterId = null,
    string? ServiceUnitType = null,
    Guid? ServiceUnitId = null,
    Guid? OrderedByUserId = null,
    string? CaseSource = null,
    Guid? PayerId = null,
    decimal? Quantity = null,
    decimal? UnitPrice = null,
    decimal? ListUnitPrice = null,
    string? PriceSource = null,
    Guid? PriceListItemId = null,
    string? SettlementStatus = null) : IntegrationEvent;

// Withdraws a published item (refund of a paid service, cancellation, correction). Applying it twice, or before the item
// itself arrives, has the same result as applying it once after the item.
public sealed record ChargeableServiceVoidedIntegrationEvent(
    Guid ChargeItemId,
    string SourceModule,
    Guid TenantId,
    string ReasonCode,
    Guid? VoidedByUserId,
    DateTimeOffset VoidedAtUtc) : IntegrationEvent;
