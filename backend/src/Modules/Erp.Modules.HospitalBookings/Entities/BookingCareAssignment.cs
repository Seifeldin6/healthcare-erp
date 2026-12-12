using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

// A nurse on a booking's care team. Part of the HospitalBooking aggregate: created and closed only through the booking.
// A removed assignment keeps its row with UnassignedAtUtc set (history), and only an open assignment counts for access.
public class BookingCareAssignment : BaseEntity
{
    public Guid BookingId { get; private set; }
    public Guid NurseUserId { get; private set; }
    public Guid AssignedByUserId { get; private set; }
    public DateTimeOffset AssignedAtUtc { get; private set; }
    public Guid? UnassignedByUserId { get; private set; }
    public DateTimeOffset? UnassignedAtUtc { get; private set; }

    private BookingCareAssignment() { }

    public bool IsActive => UnassignedAtUtc is null;

    internal static BookingCareAssignment Create(Guid id, Guid bookingId, Guid nurseUserId, Guid assignedByUserId, DateTimeOffset now)
        => new()
        {
            Id = id,
            BookingId = bookingId,
            NurseUserId = nurseUserId,
            AssignedByUserId = assignedByUserId,
            AssignedAtUtc = now
        };

    internal void Close(Guid byUserId, DateTimeOffset now)
    {
        UnassignedByUserId = byUserId;
        UnassignedAtUtc = now;
        UpdatedAt = now;
    }
}
