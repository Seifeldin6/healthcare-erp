using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class PractitionerScheduleSlot : BaseEntity
{
    public Guid HospitalCenterId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid DoctorUserId { get; private set; }
    public string DoctorName { get; private set; } = string.Empty;
    public string Specialty { get; private set; } = string.Empty;
    public DateTimeOffset StartAtUtc { get; private set; }
    public DateTimeOffset EndAtUtc { get; private set; }
    public decimal ConsultationFee { get; private set; }
    public HospitalSlotStatus Status { get; private set; } = HospitalSlotStatus.Available;
    public DateTimeOffset? HeldUntilUtc { get; private set; }
    public Guid? HeldByPatientId { get; private set; }
    public uint RowVersion { get; private set; }

    // Set when the fee was taken from the tenant's price list at creation: the fee stays the snapshot the patient pays,
    // these only tell the chargeable item where the price came from.
    public Guid? FeePriceListItemId { get; private set; }
    public string? FeeServiceCode { get; private set; }
    public string? FeeServiceName { get; private set; }

    private PractitionerScheduleSlot() { }

    public static PractitionerScheduleSlot Create(
        Guid hospitalCenterId,
        Guid departmentId,
        Guid doctorUserId,
        string doctorName,
        string specialty,
        DateTimeOffset startAtUtc,
        DateTimeOffset endAtUtc,
        decimal consultationFee,
        Guid? feePriceListItemId = null,
        string? feeServiceCode = null,
        string? feeServiceName = null)
    {
        return new PractitionerScheduleSlot
        {
            HospitalCenterId = hospitalCenterId,
            DepartmentId = departmentId,
            DoctorUserId = doctorUserId,
            DoctorName = doctorName,
            Specialty = specialty,
            StartAtUtc = startAtUtc.ToUniversalTime(),
            EndAtUtc = endAtUtc.ToUniversalTime(),
            ConsultationFee = consultationFee,
            FeePriceListItemId = feePriceListItemId,
            FeeServiceCode = feeServiceCode,
            FeeServiceName = feeServiceName,
            Status = HospitalSlotStatus.Available
        };
    }

    public void Hold(DateTimeOffset heldUntilUtc, Guid? patientId = null)
    {
        Status = HospitalSlotStatus.Held;
        HeldUntilUtc = heldUntilUtc.ToUniversalTime();
        HeldByPatientId = patientId;
    }

    public void MarkBooked()
    {
        Status = HospitalSlotStatus.Booked;
        HeldUntilUtc = null;
        HeldByPatientId = null;
    }

    public void Release()
    {
        Status = HospitalSlotStatus.Available;
        HeldUntilUtc = null;
        HeldByPatientId = null;
    }
}
