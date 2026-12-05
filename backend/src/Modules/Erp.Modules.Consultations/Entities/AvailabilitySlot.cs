using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Consultations.Entities;

public class AvailabilitySlot : BaseEntity
{
    public Guid ConsultantProfileId { get; private set; }
    public DateTimeOffset StartAtUtc { get; private set; }
    public DateTimeOffset EndAtUtc { get; private set; }
    public SlotStatus Status { get; private set; } = SlotStatus.Available;
    public Guid? ConsultationId { get; private set; }
    public DateTimeOffset? HeldUntilUtc { get; private set; }
    public uint RowVersion { get; private set; }

    private AvailabilitySlot() { }

    public static AvailabilitySlot Create(
        Guid consultantProfileId,
        DateTimeOffset startAtUtc,
        DateTimeOffset endAtUtc)
    {
        return new AvailabilitySlot
        {
            ConsultantProfileId = consultantProfileId,
            StartAtUtc = startAtUtc.ToUniversalTime(),
            EndAtUtc = endAtUtc.ToUniversalTime(),
            Status = SlotStatus.Available
        };
    }

    public void Hold(Guid consultationId, DateTimeOffset heldUntilUtc)
    {
        Status = SlotStatus.Held;
        ConsultationId = consultationId;
        HeldUntilUtc = heldUntilUtc.ToUniversalTime();
    }

    public void ExtendHold(DateTimeOffset heldUntilUtc)
    {
        HeldUntilUtc = heldUntilUtc.ToUniversalTime();
    }

    public void Book()
    {
        Status = SlotStatus.Booked;
        HeldUntilUtc = null;
    }

    public void Release()
    {
        Status = SlotStatus.Available;
        ConsultationId = null;
        HeldUntilUtc = null;
    }

    public void Block()
    {
        Status = SlotStatus.Blocked;
        ConsultationId = null;
        HeldUntilUtc = null;
    }
}
