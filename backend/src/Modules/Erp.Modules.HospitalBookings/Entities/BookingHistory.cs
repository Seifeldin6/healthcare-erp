using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class BookingHistory : BaseEntity
{
    public Guid BookingId { get; private set; }
    public BookingHistoryAction ActionType { get; private set; }
    public Guid PerformedByUserId { get; private set; }
    public string PerformedByRole { get; private set; } = string.Empty;
    public Guid? PreviousSlotId { get; private set; }
    public Guid? NewSlotId { get; private set; }
    public DateTimeOffset? PreviousStartUtc { get; private set; }
    public DateTimeOffset? NewStartUtc { get; private set; }
    public Guid? SwappedWithBookingId { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private BookingHistory() { }

    public static BookingHistory Create(
        Guid bookingId,
        BookingHistoryAction actionType,
        Guid performedByUserId,
        string performedByRole,
        Guid? previousSlotId = null,
        Guid? newSlotId = null,
        DateTimeOffset? previousStartUtc = null,
        DateTimeOffset? newStartUtc = null,
        Guid? swappedWithBookingId = null,
        string? notes = null)
    {
        return new BookingHistory
        {
            BookingId = bookingId,
            ActionType = actionType,
            PerformedByUserId = performedByUserId,
            PerformedByRole = performedByRole,
            PreviousSlotId = previousSlotId,
            NewSlotId = newSlotId,
            PreviousStartUtc = previousStartUtc,
            NewStartUtc = newStartUtc,
            SwappedWithBookingId = swappedWithBookingId,
            Notes = notes,
            OccurredAtUtc = DateTimeOffset.UtcNow
        };
    }
}
