using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class HospitalBooking : BaseEntity
{
    public string BookingNumber { get; private set; } = string.Empty;
    public Guid HospitalCenterId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid? ScheduleSlotId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid DoctorUserId { get; private set; }
    public string DoctorName { get; private set; } = string.Empty;
    public string Specialty { get; private set; } = string.Empty;
    public BookingType BookingType { get; private set; }
    public BookingPriority Priority { get; private set; } = BookingPriority.Normal;
    public BookingStatus Status { get; private set; } = BookingStatus.Confirmed;
    public BookingPaymentMethod PaymentMethod { get; private set; }
    public BookingPaymentStatus PaymentStatus { get; private set; }
    public decimal PaidAmount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public DateTimeOffset? PaidAtUtc { get; private set; }
    public string? CancellationReason { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public Guid? CancelledByUserId { get; private set; }
    public DateTimeOffset ScheduledStartUtc { get; private set; }
    public DateTimeOffset ScheduledEndUtc { get; private set; }
    public DateTimeOffset BookedAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ArrivedAtUtc { get; private set; }
    public int QueueNumber { get; private set; }
    public string? ReferralSourceType { get; private set; }
    public Guid? ReferralReferenceId { get; private set; }
    public string? ReferralNotes { get; private set; }
    public uint RowVersion { get; private set; }

    private HospitalBooking() { }

    public static HospitalBooking Create(
        string bookingNumber,
        Guid hospitalCenterId,
        Guid departmentId,
        Guid? scheduleSlotId,
        Guid patientId,
        Guid doctorUserId,
        string doctorName,
        string specialty,
        BookingType bookingType,
        BookingPriority priority,
        BookingPaymentMethod paymentMethod,
        decimal paidAmount,
        string currency,
        DateTimeOffset scheduledStartUtc,
        DateTimeOffset scheduledEndUtc,
        int queueNumber,
        string? referralSourceType = null,
        Guid? referralReferenceId = null,
        string? referralNotes = null)
    {
        var now = DateTimeOffset.UtcNow;
        return new HospitalBooking
        {
            BookingNumber = bookingNumber,
            HospitalCenterId = hospitalCenterId,
            DepartmentId = departmentId,
            ScheduleSlotId = scheduleSlotId,
            PatientId = patientId,
            DoctorUserId = doctorUserId,
            DoctorName = doctorName,
            Specialty = specialty,
            BookingType = bookingType,
            Priority = priority,
            Status = BookingStatus.Confirmed,
            PaymentMethod = paymentMethod,
            PaymentStatus = BookingPaymentStatus.Paid,
            PaidAmount = paidAmount,
            Currency = currency,
            PaidAtUtc = now,
            ScheduledStartUtc = scheduledStartUtc.ToUniversalTime(),
            ScheduledEndUtc = scheduledEndUtc.ToUniversalTime(),
            BookedAtUtc = now,
            ArrivedAtUtc = bookingType == BookingType.WalkIn ? now : null,
            QueueNumber = queueNumber,
            ReferralSourceType = referralSourceType,
            ReferralReferenceId = referralReferenceId,
            ReferralNotes = referralNotes
        };
    }

    public static HospitalBooking CreatePendingOnline(
        string bookingNumber,
        Guid hospitalCenterId,
        Guid departmentId,
        Guid scheduleSlotId,
        Guid patientId,
        Guid doctorUserId,
        string doctorName,
        string specialty,
        BookingPriority priority,
        decimal feeAmount,
        string currency,
        DateTimeOffset scheduledStartUtc,
        DateTimeOffset scheduledEndUtc,
        int queueNumber,
        string? referralSourceType = null,
        Guid? referralReferenceId = null,
        string? referralNotes = null)
    {
        var now = DateTimeOffset.UtcNow;
        return new HospitalBooking
        {
            BookingNumber = bookingNumber,
            HospitalCenterId = hospitalCenterId,
            DepartmentId = departmentId,
            ScheduleSlotId = scheduleSlotId,
            PatientId = patientId,
            DoctorUserId = doctorUserId,
            DoctorName = doctorName,
            Specialty = specialty,
            BookingType = BookingType.Online,
            Priority = priority,
            Status = BookingStatus.PendingPayment,
            PaymentMethod = BookingPaymentMethod.OnlineGateway,
            PaymentStatus = BookingPaymentStatus.Pending,
            PaidAmount = feeAmount,
            Currency = currency,
            PaidAtUtc = null,
            ScheduledStartUtc = scheduledStartUtc.ToUniversalTime(),
            ScheduledEndUtc = scheduledEndUtc.ToUniversalTime(),
            BookedAtUtc = now,
            QueueNumber = queueNumber,
            ReferralSourceType = referralSourceType,
            ReferralReferenceId = referralReferenceId,
            ReferralNotes = referralNotes
        };
    }

    public void ConfirmOnlinePayment(decimal paidAmount, string currency)
    {
        Status = BookingStatus.Confirmed;
        PaymentStatus = BookingPaymentStatus.Paid;
        PaidAmount = paidAmount;
        Currency = currency;
        PaidAtUtc = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void CheckIn()
    {
        Status = BookingStatus.CheckedIn;
        ArrivedAtUtc ??= DateTimeOffset.UtcNow;
    }

    public void Reschedule(Guid? newSlotId, DateTimeOffset newStartUtc, DateTimeOffset newEndUtc)
    {
        ScheduleSlotId = newSlotId;
        ScheduledStartUtc = newStartUtc.ToUniversalTime();
        ScheduledEndUtc = newEndUtc.ToUniversalTime();
    }

    public void MarkCompleted() => Status = BookingStatus.Completed;

    public void MarkCancelled(string? reason = null, Guid? cancelledByUserId = null)
    {
        Status = BookingStatus.Cancelled;
        if (!string.IsNullOrWhiteSpace(reason))
            CancellationReason = reason;
        CancelledAtUtc = DateTimeOffset.UtcNow;
        CancelledByUserId = cancelledByUserId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkRefundPending()
    {
        PaymentStatus = BookingPaymentStatus.RefundPending;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkRefunded()
    {
        PaymentStatus = BookingPaymentStatus.Refunded;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkRefundedAtDesk()
    {
        PaymentStatus = BookingPaymentStatus.RefundedAtDesk;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkNoShow() => Status = BookingStatus.NoShow;
}
