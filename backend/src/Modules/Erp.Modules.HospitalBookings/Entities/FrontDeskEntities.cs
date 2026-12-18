using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.HospitalBookings.Entities;

public enum CashDrawerShiftStatus
{
    Open,
    Closed
}

// A cashier's drawer at one branch from opening to closing. Totals are never sent by the client: collections and refunds
// are the desk payments and desk refunds the server attached to the shift, and the closing snapshot (expected cash,
// counted cash, variance) is computed on the server when the shift closes. A shift can be opened offline with a
// client-generated id; one cashier has at most one open shift per branch.
public class CashDrawerShift : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid HospitalCenterId { get; private set; }
    public Guid CashierUserId { get; private set; }
    public CashDrawerShiftStatus Status { get; private set; }
    public decimal OpeningBalance { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DateTimeOffset OpenedAtUtc { get; private set; }
    public DateTimeOffset? OpenedOnDeviceAtUtc { get; private set; }
    public DateTimeOffset? ClosedAtUtc { get; private set; }
    public Guid? ClosedByUserId { get; private set; }
    public decimal? CashCollected { get; private set; }
    public decimal? CashRefunded { get; private set; }
    public decimal? NonCashCollected { get; private set; }
    public decimal? ExpectedCash { get; private set; }
    public decimal? CountedCash { get; private set; }
    public decimal? Variance { get; private set; }
    public string? ClosingNotes { get; private set; }
    public uint RowVersion { get; private set; }

    private CashDrawerShift() { }

    public static CashDrawerShift Open(Guid? id, Guid tenantId, Guid hospitalCenterId, Guid cashierUserId, decimal openingBalance, string currency, DateTimeOffset? openedOnDeviceAtUtc, DateTimeOffset now)
    {
        if (openingBalance < 0)
            throw new DomainException("INVALID_AMOUNT", "The opening balance cannot be negative.", 400);

        return new CashDrawerShift
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            HospitalCenterId = hospitalCenterId,
            CashierUserId = cashierUserId,
            Status = CashDrawerShiftStatus.Open,
            OpeningBalance = openingBalance,
            Currency = currency,
            OpenedAtUtc = now,
            OpenedOnDeviceAtUtc = openedOnDeviceAtUtc?.ToUniversalTime()
        };
    }

    public void Close(Guid closedByUserId, decimal cashCollected, decimal cashRefunded, decimal nonCashCollected, decimal countedCash, string? notes, DateTimeOffset now)
    {
        if (Status != CashDrawerShiftStatus.Open)
            throw new DomainException("CASH_DRAWER_SHIFT_CLOSED", "The cash drawer shift is already closed.");
        if (countedCash < 0)
            throw new DomainException("INVALID_AMOUNT", "The counted cash cannot be negative.", 400);

        var expected = OpeningBalance + cashCollected - cashRefunded;
        var variance = countedCash - expected;

        // A difference between the drawer and the records is accepted only with an explanation; it is recorded and audited.
        if (variance != 0 && string.IsNullOrWhiteSpace(notes))
            throw new DomainException("VALIDATION_ERROR", "A note explaining the difference between counted and expected cash is required.", 400);

        Status = CashDrawerShiftStatus.Closed;
        ClosedAtUtc = now;
        ClosedByUserId = closedByUserId;
        CashCollected = cashCollected;
        CashRefunded = cashRefunded;
        NonCashCollected = nonCashCollected;
        ExpectedCash = expected;
        CountedCash = countedCash;
        Variance = variance;
        ClosingNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        UpdatedAt = now;
    }
}

// Last receipt number issued per branch (center); incremented by an upsert that keeps the row locked until the payment's
// transaction ends, so a rolled-back payment never consumes a number (gapless).
public class ReceiptCounter
{
    public Guid HospitalCenterId { get; private set; }
    public long LastNumber { get; private set; }

    private ReceiptCounter() { }
}

// A doctor's weekly working hours at one branch, in the branch's local time (HospitalBookings:TimeZone). A doctor with no
// rows at a branch has no restriction there.
public class DoctorWorkingHours : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid HospitalCenterId { get; private set; }
    public Guid DoctorUserId { get; private set; }
    public DayOfWeek DayOfWeek { get; private set; }
    public TimeOnly StartLocalTime { get; private set; }
    public TimeOnly EndLocalTime { get; private set; }

    private DoctorWorkingHours() { }

    public static DoctorWorkingHours Create(Guid tenantId, Guid hospitalCenterId, Guid doctorUserId, DayOfWeek day, TimeOnly start, TimeOnly end)
    {
        if (end <= start)
            throw new DomainException("VALIDATION_ERROR", "Working hours must end after they start.", 400);

        return new DoctorWorkingHours
        {
            TenantId = tenantId,
            HospitalCenterId = hospitalCenterId,
            DoctorUserId = doctorUserId,
            DayOfWeek = day,
            StartLocalTime = start,
            EndLocalTime = end
        };
    }
}

public enum ScheduleBlockKind
{
    Vacation,
    Holiday
}

// Time when no new slot may be published: a doctor's vacation, or a holiday of one branch or of the whole tenant.
public class ScheduleBlock : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid? HospitalCenterId { get; private set; }
    public Guid? DoctorUserId { get; private set; }
    public ScheduleBlockKind Kind { get; private set; }
    public DateTimeOffset StartUtc { get; private set; }
    public DateTimeOffset EndUtc { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid CreatedByUserId { get; private set; }

    private ScheduleBlock() { }

    public static ScheduleBlock Create(Guid tenantId, Guid? hospitalCenterId, Guid? doctorUserId, ScheduleBlockKind kind, DateTimeOffset startUtc, DateTimeOffset endUtc, string reason, Guid createdByUserId)
    {
        if (endUtc <= startUtc)
            throw new DomainException("VALIDATION_ERROR", "A block must end after it starts.", 400);
        if (kind == ScheduleBlockKind.Vacation && doctorUserId is null)
            throw new DomainException("VALIDATION_ERROR", "A vacation belongs to a doctor.", 400);
        if (kind == ScheduleBlockKind.Holiday && doctorUserId is not null)
            throw new DomainException("VALIDATION_ERROR", "A holiday applies to a branch or the whole tenant, not to one doctor.", 400);

        return new ScheduleBlock
        {
            TenantId = tenantId,
            HospitalCenterId = hospitalCenterId,
            DoctorUserId = doctorUserId,
            Kind = kind,
            StartUtc = startUtc.ToUniversalTime(),
            EndUtc = endUtc.ToUniversalTime(),
            Reason = reason.Trim(),
            CreatedByUserId = createdByUserId
        };
    }
}

public enum WaitlistStatus
{
    Waiting,
    Offered,
    Booked,
    Expired,
    Cancelled
}

// A patient waiting for a slot of one doctor, at one branch, on one local day. A released slot is held for the first
// eligible waiting patient (first come, first served) with a pending booking; paying it books the slot.
public class WaitlistEntry : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid HospitalCenterId { get; private set; }
    public Guid DoctorUserId { get; private set; }
    public Guid PatientId { get; private set; }
    public DateOnly PreferredDate { get; private set; }
    public WaitlistStatus Status { get; private set; }
    public Guid? OfferedSlotId { get; private set; }
    public Guid? OfferedBookingId { get; private set; }
    public DateTimeOffset? OfferedAtUtc { get; private set; }
    public DateTimeOffset? OfferExpiresAtUtc { get; private set; }

    private WaitlistEntry() { }

    public bool IsActive => Status is WaitlistStatus.Waiting or WaitlistStatus.Offered;

    public static WaitlistEntry Join(Guid tenantId, Guid hospitalCenterId, Guid doctorUserId, Guid patientId, DateOnly preferredDate)
        => new()
        {
            TenantId = tenantId,
            HospitalCenterId = hospitalCenterId,
            DoctorUserId = doctorUserId,
            PatientId = patientId,
            PreferredDate = preferredDate,
            Status = WaitlistStatus.Waiting
        };

    public void Offer(Guid slotId, Guid bookingId, DateTimeOffset expiresAtUtc, DateTimeOffset now)
    {
        if (Status != WaitlistStatus.Waiting)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"A waitlist entry in status '{Status}' cannot receive an offer.");
        Status = WaitlistStatus.Offered;
        OfferedSlotId = slotId;
        OfferedBookingId = bookingId;
        OfferedAtUtc = now;
        OfferExpiresAtUtc = expiresAtUtc;
        UpdatedAt = now;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (!IsActive)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"A waitlist entry in status '{Status}' cannot be cancelled.");
        Status = WaitlistStatus.Cancelled;
        UpdatedAt = now;
    }
}

// Free follow-up visits per doctor: a visit with the same doctor within Days after a completed visit costs nothing, once
// per completed visit. Zero days switches the benefit off.
public class DoctorFollowUpPolicy : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid DoctorUserId { get; private set; }
    public int FreeFollowUpDays { get; private set; }
    public Guid UpdatedByUserId { get; private set; }

    private DoctorFollowUpPolicy() { }

    public static DoctorFollowUpPolicy Create(Guid tenantId, Guid doctorUserId)
        => new() { TenantId = tenantId, DoctorUserId = doctorUserId };

    public void Set(int days, Guid byUserId, DateTimeOffset now)
    {
        if (days is < 0 or > 90)
            throw new DomainException("VALIDATION_ERROR", "The free follow-up window must be between 0 and 90 days.", 400);
        FreeFollowUpDays = days;
        UpdatedByUserId = byUserId;
        UpdatedAt = now;
    }
}

// Rating (1 to 5) and comment after a completed visit, visible to the tenant only (never to SuperAdmin), without the
// patient's identity.
public class VisitFeedback : BaseEntity
{
    public Guid BookingId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid HospitalCenterId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid DoctorUserId { get; private set; }
    public string DoctorName { get; private set; } = string.Empty;
    public int Rating { get; private set; }
    public string? Comment { get; private set; }
    public DateTimeOffset SubmittedAtUtc { get; private set; }

    private VisitFeedback() { }

    public static VisitFeedback Submit(HospitalBooking booking, Guid tenantId, int rating, string? comment, DateTimeOffset now)
    {
        if (rating is < 1 or > 5)
            throw new DomainException("VALIDATION_ERROR", "The rating must be between 1 and 5.", 400);

        return new VisitFeedback
        {
            BookingId = booking.Id,
            PatientId = booking.PatientId,
            TenantId = tenantId,
            HospitalCenterId = booking.HospitalCenterId,
            DepartmentId = booking.DepartmentId,
            DoctorUserId = booking.DoctorUserId,
            DoctorName = booking.DoctorName,
            Rating = rating,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
            SubmittedAtUtc = now
        };
    }
}

// One row per record a patient merge re-pointed, so undoing the merge moves exactly these rows back.
public class PatientMergeMove
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid MergeId { get; private set; }
    public string EntityType { get; private set; } = string.Empty;
    public Guid EntityId { get; private set; }
    public Guid SourcePatientId { get; private set; }
    public Guid TargetPatientId { get; private set; }
    public DateTimeOffset MovedAtUtc { get; private set; }
    public DateTimeOffset? RevertedAtUtc { get; private set; }

    private PatientMergeMove() { }

    public static PatientMergeMove Record(Guid mergeId, string entityType, Guid entityId, Guid sourcePatientId, Guid targetPatientId, DateTimeOffset now)
        => new()
        {
            MergeId = mergeId,
            EntityType = entityType,
            EntityId = entityId,
            SourcePatientId = sourcePatientId,
            TargetPatientId = targetPatientId,
            MovedAtUtc = now
        };

    public void Revert(DateTimeOffset now) => RevertedAtUtc = now;
}
