using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Accounting.Entities;

// Aggregate root of a tenant's prices. Prices are history rows: a change closes the current row and opens the next one
// in the same transaction, so a price that was valid at any instant can always be read back and a published charge item
// never changes. Every change touches the list row, whose xmin token makes two concurrent edits of one list conflict.
public class PriceList : BaseEntity
{
    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public PriceListKind Kind { get; private set; }
    public Guid? PayerId { get; private set; }
    public Guid? BranchId { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public bool IsDefault { get; private set; }
    public PriceListStatus Status { get; private set; } = PriceListStatus.Active;
    public DateTimeOffset? ArchivedAtUtc { get; private set; }
    public Guid? ArchivedByUserId { get; private set; }
    public string? ArchiveReason { get; private set; }
    public uint RowVersion { get; private set; }

    private PriceList() { }

    public static PriceList Create(
        Guid? id,
        Guid tenantId,
        string name,
        PriceListKind kind,
        Guid? payerId,
        Guid? branchId,
        string currency,
        bool isDefault,
        Guid createdByUserId)
    {
        var list = new PriceList
        {
            TenantId = tenantId,
            Name = name.Trim(),
            Kind = kind,
            PayerId = kind == PriceListKind.Payer ? payerId : null,
            BranchId = branchId,
            Currency = currency,
            IsDefault = isDefault,
            Status = PriceListStatus.Active,
            CreatedBy = createdByUserId.ToString()
        };
        if (id is { } clientId)
            list.Id = clientId;
        return list;
    }

    public bool SameScopeAs(PriceList other)
        => other.TenantId == TenantId && other.Kind == Kind && other.PayerId == PayerId && other.BranchId == BranchId;

    // Returns the new current row, or null when the price is already the current one (nothing changes, nothing is audited).
    public PriceListItem? SetPrice(PriceListItem? current, BillableService service, decimal unitPrice, Guid byUserId, string? reason, DateTimeOffset now)
    {
        EnsureActive();
        if (service.TenantId != TenantId)
            throw new DomainException("BILLABLE_SERVICE_NOT_FOUND", "The billable service does not exist in this tenant's catalog.", 404);
        if (!service.IsActive)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The billable service is inactive; activate it before pricing it.");
        if (unitPrice < 0)
            throw new DomainException("INVALID_AMOUNT", "A price cannot be negative.", 400);
        if (current is not null && (current.PriceListId != Id || current.BillableServiceId != service.Id || current.ValidToUtc is not null))
            throw new InvalidOperationException("The current price row does not belong to this list and service.");

        if (current is not null && current.UnitPrice == unitPrice)
            return null;

        current?.Close(now);
        Touch(byUserId, now);
        return PriceListItem.Open(TenantId, Id, service.Id, unitPrice, now, byUserId, reason);
    }

    public void MakeDefault(Guid byUserId, DateTimeOffset now)
    {
        EnsureActive();
        IsDefault = true;
        Touch(byUserId, now);
    }

    public void ClearDefault(Guid byUserId, DateTimeOffset now)
    {
        IsDefault = false;
        Touch(byUserId, now);
    }

    public void Archive(Guid byUserId, string reason, DateTimeOffset now)
    {
        EnsureActive();
        if (IsDefault)
            throw new DomainException("PRICE_LIST_IN_USE", "The default price list of its scope cannot be archived; make another list the default first.");

        Status = PriceListStatus.Archived;
        ArchivedAtUtc = now;
        ArchivedByUserId = byUserId;
        ArchiveReason = reason.Trim();
        Touch(byUserId, now);
    }

    private void EnsureActive()
    {
        if (Status != PriceListStatus.Active)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The price list is archived.");
    }

    private void Touch(Guid byUserId, DateTimeOffset now)
    {
        UpdatedAt = now;
        UpdatedBy = byUserId.ToString();
    }
}

// One price of one service in one list for a period. Rows are never edited after they close and never deleted.
public class PriceListItem : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid PriceListId { get; private set; }
    public Guid BillableServiceId { get; private set; }
    public decimal UnitPrice { get; private set; }
    public DateTimeOffset ValidFromUtc { get; private set; }
    public DateTimeOffset? ValidToUtc { get; private set; }
    public Guid ChangedByUserId { get; private set; }
    public string? ChangeReason { get; private set; }

    private PriceListItem() { }

    internal static PriceListItem Open(Guid tenantId, Guid priceListId, Guid serviceId, decimal unitPrice, DateTimeOffset now, Guid byUserId, string? reason)
        => new()
        {
            TenantId = tenantId,
            PriceListId = priceListId,
            BillableServiceId = serviceId,
            UnitPrice = unitPrice,
            ValidFromUtc = now,
            ChangedByUserId = byUserId,
            ChangeReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            CreatedBy = byUserId.ToString()
        };

    internal void Close(DateTimeOffset now)
    {
        ValidToUtc = now;
        UpdatedAt = now;
    }
}
