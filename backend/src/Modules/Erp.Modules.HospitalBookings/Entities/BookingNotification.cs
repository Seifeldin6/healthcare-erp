using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class BookingNotification : BaseEntity
{
    public Guid BookingId { get; private set; }
    public Guid PatientId { get; private set; }
    public string NotificationType { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public bool IsRead { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private BookingNotification() { }

    public static BookingNotification Create(
        Guid bookingId,
        Guid patientId,
        string notificationType,
        string message)
    {
        return new BookingNotification
        {
            BookingId = bookingId,
            PatientId = patientId,
            NotificationType = notificationType,
            Message = message,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
    }

    public void MarkAsRead() => IsRead = true;
}
