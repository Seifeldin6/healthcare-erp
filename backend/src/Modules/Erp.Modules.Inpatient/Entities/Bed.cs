using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Inpatient.Entities;

// A bed and its occupancy state. Every transition goes through these methods and is saved with the xmin token, so two
// desks can never place two patients in one bed; the partial unique index on open bed stays is the last guard. Each
// change returns the history row the caller stores in the same transaction.
public class Bed : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid RoomId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public BedStatus Status { get; private set; } = BedStatus.Available;
    public DateTimeOffset StatusChangedAtUtc { get; private set; }
    public Guid? ReservedForRequestId { get; private set; }
    public DateTimeOffset? ReservedUntilUtc { get; private set; }
    public Guid? CurrentAdmissionId { get; private set; }
    public bool IsActive { get; private set; } = true;
    public uint RowVersion { get; private set; }

    private Bed() { }

    public static Bed Create(Guid? id, Guid tenantId, Guid roomId, string label, string actor, DateTimeOffset now)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            RoomId = roomId,
            Label = label.Trim(),
            StatusChangedAtUtc = now,
            CreatedBy = actor,
            UpdatedBy = actor
        };

    public void Rename(string label, string actor)
    {
        Label = label.Trim();
        Touch(actor, DateTimeOffset.UtcNow);
    }

    public void SetActive(bool isActive, string actor)
    {
        if (!isActive && Status is not (BedStatus.Available or BedStatus.OutOfService))
            throw new DomainException("BED_IN_USE", "An occupied, reserved or uncleaned bed cannot be deactivated.");
        IsActive = isActive;
        Touch(actor, DateTimeOffset.UtcNow);
    }

    public BedStatusHistory Reserve(Guid requestId, DateTimeOffset until, Guid byUserId, DateTimeOffset now)
    {
        if (!IsActive || Status != BedStatus.Available)
            throw NotAvailable();
        ReservedForRequestId = requestId;
        ReservedUntilUtc = until;
        return Move(BedStatus.Reserved, byUserId, "Reserved for an admission request", now);
    }

    public BedStatusHistory ReleaseReservation(Guid byUserId, string reason, DateTimeOffset now)
    {
        if (Status != BedStatus.Reserved)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The bed is not reserved.");
        ReservedForRequestId = null;
        ReservedUntilUtc = null;
        return Move(BedStatus.Available, byUserId, reason, now);
    }

    // Free beds take any admission; a reserved bed only the admission of the request that reserved it.
    public BedStatusHistory Occupy(Guid admissionId, Guid? requestId, Guid byUserId, DateTimeOffset now)
    {
        var free = Status == BedStatus.Available || (Status == BedStatus.Reserved && requestId is not null && ReservedForRequestId == requestId);
        if (!IsActive || !free)
            throw NotAvailable();
        ReservedForRequestId = null;
        ReservedUntilUtc = null;
        CurrentAdmissionId = admissionId;
        return Move(BedStatus.Occupied, byUserId, null, now);
    }

    // After a discharge or a transfer the bed is cleaned before the next patient; an admission cancelled in error frees
    // it at once (nobody actually used it).
    public BedStatusHistory Vacate(bool needsCleaning, Guid byUserId, string reason, DateTimeOffset now)
    {
        if (Status != BedStatus.Occupied)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The bed is not occupied.");
        CurrentAdmissionId = null;
        return Move(needsCleaning ? BedStatus.Cleaning : BedStatus.Available, byUserId, reason, now);
    }

    public BedStatusHistory MarkClean(Guid byUserId, DateTimeOffset now)
    {
        if (Status != BedStatus.Cleaning)
            throw new DomainException("INVALID_STATUS_TRANSITION", "Only a bed being cleaned can be marked clean.");
        return Move(BedStatus.Available, byUserId, null, now);
    }

    public BedStatusHistory TakeOutOfService(Guid byUserId, string reason, DateTimeOffset now)
    {
        if (Status is not (BedStatus.Available or BedStatus.Cleaning))
            throw new DomainException("INVALID_STATUS_TRANSITION", "Only a free bed or a bed being cleaned can be taken out of service.");
        return Move(BedStatus.OutOfService, byUserId, reason, now);
    }

    public BedStatusHistory ReturnToService(Guid byUserId, DateTimeOffset now)
    {
        if (Status != BedStatus.OutOfService)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The bed is not out of service.");
        return Move(BedStatus.Available, byUserId, null, now);
    }

    private BedStatusHistory Move(BedStatus to, Guid byUserId, string? reason, DateTimeOffset now)
    {
        var from = Status;
        Status = to;
        StatusChangedAtUtc = now;
        Touch(byUserId.ToString(), now);
        return BedStatusHistory.Create(Id, from, to, reason, byUserId, now);
    }

    private void Touch(string actor, DateTimeOffset now)
    {
        UpdatedBy = actor;
        UpdatedAt = now;
    }

    private static DomainException NotAvailable()
        => new("BED_NOT_AVAILABLE", "The bed is not available.");
}

public class BedStatusHistory
{
    public Guid Id { get; private set; }
    public Guid BedId { get; private set; }
    public BedStatus FromStatus { get; private set; }
    public BedStatus ToStatus { get; private set; }
    public string? Reason { get; private set; }
    public Guid ChangedByUserId { get; private set; }
    public DateTimeOffset ChangedAtUtc { get; private set; }

    private BedStatusHistory() { }

    public static BedStatusHistory Create(Guid bedId, BedStatus from, BedStatus to, string? reason, Guid byUserId, DateTimeOffset now)
        => new()
        {
            Id = Guid.NewGuid(),
            BedId = bedId,
            FromStatus = from,
            ToStatus = to,
            Reason = reason,
            ChangedByUserId = byUserId,
            ChangedAtUtc = now
        };
}
