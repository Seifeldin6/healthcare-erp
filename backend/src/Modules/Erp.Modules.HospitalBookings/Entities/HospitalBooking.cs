using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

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
    public string Currency { get; private set; } = string.Empty;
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
    public string? PatientNotes { get; private set; }

    // First time the patient was called in (wait time runs from arrival to here) and the latest call (queue display).
    public DateTimeOffset? CalledInAtUtc { get; private set; }
    public DateTimeOffset? LastCalledAtUtc { get; private set; }
    public DateTimeOffset? AttendanceConfirmedAtUtc { get; private set; }
    public DateTimeOffset? ReminderSentAtUtc { get; private set; }

    // Gapless per branch, assigned in the transaction that records the payment; a receipt printed offline carries the
    // device's provisional reference until the queued operation reaches the server.
    public long? ReceiptSequence { get; private set; }
    public string? ReceiptNumber { get; private set; }
    public string? ProvisionalReceiptReference { get; private set; }

    // The cashier's open shift that took the desk payment, and the one that handed out a desk refund.
    public Guid? CashDrawerShiftId { get; private set; }
    public Guid? RefundCashDrawerShiftId { get; private set; }
    public DateTimeOffset? DeskRefundedAtUtc { get; private set; }

    // When the refund was completed: at the gateway (the refund event from Core) or handed out at the desk.
    public DateTimeOffset? RefundedAtUtc { get; private set; }

    public bool IsFreeFollowUp { get; private set; }
    public Guid? FollowUpOfBookingId { get; private set; }
    public uint RowVersion { get; private set; }

    private readonly List<BookingCareAssignment> _careTeam = [];
    public IReadOnlyCollection<BookingCareAssignment> CareTeam => _careTeam;

    private HospitalBooking() { }

    // Adding a nurse touches the booking row as well, so the change reaches offline devices through the bookings feed and
    // the row version guards against a concurrent change. Assigning the same nurse twice returns the open assignment.
    public BookingCareAssignment AssignNurse(Guid assignmentId, Guid nurseUserId, Guid assignedByUserId, DateTimeOffset now)
    {
        if (Status is not (BookingStatus.Confirmed or BookingStatus.CheckedIn or BookingStatus.Completed))
            throw new DomainException("INVALID_STATUS_TRANSITION", $"A nurse cannot be assigned to a booking in status '{Status}'.");

        var open = _careTeam.FirstOrDefault(a => a.IsActive && a.NurseUserId == nurseUserId);
        if (open is not null)
            return open;

        var assignment = BookingCareAssignment.Create(assignmentId, Id, nurseUserId, assignedByUserId, now);
        _careTeam.Add(assignment);
        UpdatedAt = now;
        return assignment;
    }

    public BookingCareAssignment UnassignNurse(Guid assignmentId, Guid byUserId, DateTimeOffset now)
    {
        var assignment = _careTeam.FirstOrDefault(a => a.Id == assignmentId && a.IsActive)
            ?? throw new DomainException("CARE_ASSIGNMENT_NOT_FOUND", "The care team assignment could not be found on this booking.", 404);

        assignment.Close(byUserId, now);
        UpdatedAt = now;
        return assignment;
    }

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
        string? referralNotes = null,
        Guid? id = null)
    {
        var now = DateTimeOffset.UtcNow;
        return new HospitalBooking
        {
            Id = id ?? Guid.NewGuid(),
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
        string? referralNotes = null,
        string? patientNotes = null)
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
            PatientNotes = patientNotes,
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
        if (Status != BookingStatus.PendingPayment)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot confirm the payment of a booking in status '{Status}'.");
        Status = BookingStatus.Confirmed;
        PaymentStatus = BookingPaymentStatus.Paid;
        PaidAmount = paidAmount;
        Currency = currency;
        PaidAtUtc = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetPatientNotes(string? patientNotes)
    {
        PatientNotes = patientNotes;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void CheckIn()
    {
        if (Status != BookingStatus.Confirmed)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot check in a booking in status '{Status}'.");
        Status = BookingStatus.CheckedIn;
        ArrivedAtUtc ??= DateTimeOffset.UtcNow;
    }

    public void Reschedule(Guid? newSlotId, DateTimeOffset newStartUtc, DateTimeOffset newEndUtc, Guid departmentId, int? queueNumber)
    {
        if (Status is not (BookingStatus.Confirmed or BookingStatus.CheckedIn))
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot reschedule a booking in status '{Status}'.");

        ScheduleSlotId = newSlotId;
        ScheduledStartUtc = newStartUtc.ToUniversalTime();
        ScheduledEndUtc = newEndUtc.ToUniversalTime();
        DepartmentId = departmentId;
        if (queueNumber.HasValue)
            QueueNumber = queueNumber.Value;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkCompleted()
    {
        if (Status is not (BookingStatus.CheckedIn or BookingStatus.Confirmed))
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot complete a booking in status '{Status}'.");
        Status = BookingStatus.Completed;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkCancelled(string? reason = null, Guid? cancelledByUserId = null)
    {
        if (Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot cancel a booking in status '{Status}'.");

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

    public void MarkRefundedAtDesk(Guid? cashDrawerShiftId = null)
    {
        var now = DateTimeOffset.UtcNow;
        PaymentStatus = BookingPaymentStatus.RefundedAtDesk;
        RefundCashDrawerShiftId = cashDrawerShiftId;
        DeskRefundedAtUtc = now;
        RefundedAtUtc = now;
        UpdatedAt = now;
    }

    public void AssignReceipt(long sequence, string? provisionalReference)
    {
        if (ReceiptSequence is not null)
            return;
        ReceiptSequence = sequence;
        ReceiptNumber = FormatReceiptNumber(sequence);
        ProvisionalReceiptReference ??= string.IsNullOrWhiteSpace(provisionalReference) ? null : provisionalReference.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static string FormatReceiptNumber(long sequence) => $"R-{sequence:D8}";

    public void AttachToCashDrawerShift(Guid shiftId)
    {
        CashDrawerShiftId = shiftId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    // Desk free follow-up: the listed fee is waived (audited by the caller as a fee override).
    public void ApplyFreeFollowUp(Guid originalBookingId)
    {
        IsFreeFollowUp = true;
        FollowUpOfBookingId = originalBookingId;
        PaymentMethod = BookingPaymentMethod.FreeFollowUp;
        PaidAmount = 0m;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    // Online free follow-up: the held or claimed slot is confirmed without any charge.
    public void ConfirmFreeFollowUp(Guid originalBookingId, DateTimeOffset now)
    {
        if (Status != BookingStatus.PendingPayment)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot confirm a booking in status '{Status}' as a free follow-up.");
        ApplyFreeFollowUp(originalBookingId);
        Status = BookingStatus.Confirmed;
        PaymentStatus = BookingPaymentStatus.Paid;
        PaidAtUtc = now;
        UpdatedAt = now;
    }

    // Arrived means checked in, or a walk-in registered at the desk (it arrives on creation).
    public bool HasArrived => Status == BookingStatus.CheckedIn || (Status == BookingStatus.Confirmed && ArrivedAtUtc is not null);

    public void CallIn(DateTimeOffset now)
    {
        if (!HasArrived)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Only an arrived patient can be called in (booking status '{Status}').");
        CalledInAtUtc ??= now;
        LastCalledAtUtc = now;
        UpdatedAt = now;
    }

    public void ConfirmAttendance(DateTimeOffset now)
    {
        if (Status != BookingStatus.Confirmed)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot confirm attendance for a booking in status '{Status}'.");
        AttendanceConfirmedAtUtc ??= now;
        UpdatedAt = now;
    }

    public void MarkNoShow()
    {
        if (Status != BookingStatus.Confirmed)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot mark a booking in status '{Status}' as no-show.");
        Status = BookingStatus.NoShow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
