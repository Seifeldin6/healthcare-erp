namespace Erp.Modules.HospitalBookings.Entities;

// Last queue number issued per center, department and UTC day; incremented atomically inside the booking transaction.
public class QueueCounter
{
    public Guid HospitalCenterId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public DateOnly QueueDate { get; private set; }
    public int LastNumber { get; private set; }

    private QueueCounter() { }
}
