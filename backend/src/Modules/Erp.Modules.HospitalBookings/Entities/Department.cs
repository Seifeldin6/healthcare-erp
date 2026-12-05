using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class Department : BaseEntity
{
    public Guid HospitalCenterId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Specialty { get; private set; } = string.Empty;
    public string? RoomNumber { get; private set; }
    public bool IsActive { get; private set; } = true;

    private Department() { }

    public static Department Create(
        Guid hospitalCenterId,
        string name,
        string specialty,
        string? roomNumber)
    {
        return new Department
        {
            HospitalCenterId = hospitalCenterId,
            Name = name,
            Specialty = specialty,
            RoomNumber = roomNumber
        };
    }

    public static Department Create(
        Guid id,
        Guid hospitalCenterId,
        string name,
        string specialty,
        string? roomNumber)
    {
        var dept = Create(hospitalCenterId, name, specialty, roomNumber);
        dept.Id = id;
        return dept;
    }
}
