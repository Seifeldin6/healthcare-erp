using Erp.Modules.HospitalBookings.Enums;

namespace Erp.Modules.HospitalBookings.Endpoints;

public sealed record CreateHospitalCenterRequest(
    string Name,
    HospitalCenterType CenterType,
    string? Address = null,
    string? Phone = null,
    bool AllowReceptionRescheduleOrSwap = false,
    Guid? TenantId = null);

public sealed record UpdateHospitalSettingsRequest(
    bool AllowReceptionRescheduleOrSwap,
    string? Reason = null);

public sealed record UpdateTenantSettingsRequest(
    bool AllowReceptionRescheduleOrSwap,
    Guid? HospitalCenterId = null,
    string? Reason = null);

public sealed record CreateDepartmentRequest(
    string Name,
    string Specialty,
    string? RoomNumber = null);

public sealed record DepartmentResponse(
    Guid Id,
    Guid HospitalCenterId,
    string Name,
    string Specialty,
    string? RoomNumber,
    bool IsActive);

public sealed record HospitalCenterResponse(
    Guid Id,
    Guid? TenantId,
    string Name,
    string CenterType,
    string? Address,
    string? Phone,
    bool AllowReceptionRescheduleOrSwap,
    bool IsActive,
    IReadOnlyList<DepartmentResponse> Departments);

public sealed record CreateScheduleSlotsRequest(
    Guid HospitalCenterId,
    Guid DepartmentId,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    DateTimeOffset StartAtUtc,
    DateTimeOffset EndAtUtc,
    decimal ConsultationFee,
    int? SlotDurationMinutes = null);

public sealed record ScheduleSlotResponse(
    Guid Id,
    Guid HospitalCenterId,
    Guid DepartmentId,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    DateTimeOffset StartAtUtc,
    DateTimeOffset EndAtUtc,
    decimal ConsultationFee,
    string Status,
    DateTimeOffset? HeldUntilUtc = null);

public sealed record DeleteScheduleSlotResponse(Guid Id, bool Deleted);

public sealed record CreateOnlineBookingRequest(
    Guid ScheduleSlotId,
    BookingPriority Priority = BookingPriority.Normal,
    string Currency = "EGP",
    string? ReferralSourceType = null,
    Guid? ReferralReferenceId = null,
    string? ReferralNotes = null);

public sealed record CreateWalkInBookingRequest(
    Guid PatientId,
    BookingPaymentMethod PaymentMethod,
    Guid? ScheduleSlotId = null,
    Guid? HospitalCenterId = null,
    Guid? DepartmentId = null,
    Guid? DoctorUserId = null,
    string? DoctorName = null,
    string? Specialty = null,
    DateTimeOffset? ScheduledStartUtc = null,
    DateTimeOffset? ScheduledEndUtc = null,
    decimal? Fee = null,
    BookingPriority Priority = BookingPriority.Normal,
    string Currency = "EGP",
    string? ReferralSourceType = null,
    Guid? ReferralReferenceId = null,
    string? ReferralNotes = null);

public sealed record RescheduleBookingRequest(
    Guid NewScheduleSlotId,
    string Reason);

public sealed record SwapBookingsRequest(
    Guid FirstBookingId,
    Guid SecondBookingId,
    string Reason);

public sealed record CancelBookingRequest(
    string? CancellationReason = null,
    string? Reason = null);

public sealed record BookingHistoryDto(
    Guid Id,
    string ActionType,
    Guid PerformedByUserId,
    string PerformedByRole,
    Guid? PreviousSlotId,
    Guid? NewSlotId,
    DateTimeOffset? PreviousStartUtc,
    DateTimeOffset? NewStartUtc,
    Guid? SwappedWithBookingId,
    string? Notes,
    DateTimeOffset OccurredAtUtc);

public sealed record BookingResponse(
    Guid Id,
    string BookingNumber,
    Guid HospitalCenterId,
    string HospitalName,
    Guid DepartmentId,
    string DepartmentName,
    Guid? ScheduleSlotId,
    Guid PatientId,
    string? PatientName,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    string BookingType,
    string Priority,
    string Status,
    string PaymentMethod,
    string PaymentStatus,
    decimal PaidAmount,
    string Currency,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset ScheduledStartUtc,
    DateTimeOffset ScheduledEndUtc,
    DateTimeOffset BookedAtUtc,
    DateTimeOffset? ArrivedAtUtc,
    int QueueNumber,
    string? ReferralSourceType,
    Guid? ReferralReferenceId,
    string? ReferralNotes,
    string? CancellationReason = null,
    DateTimeOffset? CancelledAtUtc = null);

public sealed record BookingDetailResponse(
    BookingResponse Booking,
    IReadOnlyList<BookingHistoryDto> History);

public sealed record BookingNotificationResponse(
    Guid Id,
    Guid BookingId,
    Guid PatientId,
    string NotificationType,
    string Message,
    bool IsRead,
    DateTimeOffset CreatedAtUtc);

public sealed record PrescriptionItemInput(
    string MedicationName,
    string Dosage,
    string? Frequency = null,
    string? Duration = null,
    string? Instructions = null);

public sealed record CompleteVisitRequest(
    string Diagnosis,
    string? ChiefComplaint = null,
    string? ClinicalNotes = null,
    string? VitalsJson = null,
    string? GeneralInstructions = null,
    DateTimeOffset? FollowUpDateUtc = null,
    List<PrescriptionItemInput>? PrescriptionItems = null);

public sealed record VisitPrescriptionItemDto(
    Guid Id,
    string MedicationName,
    string Dosage,
    string? Frequency,
    string? Duration,
    string? Instructions);

public sealed record VisitPrescriptionDto(
    Guid Id,
    string PrescriptionNumber,
    string DiagnosisSummary,
    string? GeneralInstructions,
    DateTimeOffset? FollowUpDateUtc,
    DateTimeOffset IssuedAtUtc,
    IReadOnlyList<VisitPrescriptionItemDto> Items);

public sealed record ClinicalVisitResponse(
    Guid Id,
    Guid BookingId,
    Guid HospitalCenterId,
    Guid DepartmentId,
    Guid PatientId,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    string? ChiefComplaint,
    string Diagnosis,
    string? ClinicalNotes,
    string? VitalsJson,
    DateTimeOffset VisitedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    bool IsCompleted,
    VisitPrescriptionDto? Prescription);

public sealed record VisitPrintResponse(
    Guid VisitId,
    string BookingNumber,
    string HospitalName,
    string? HospitalAddress,
    string? HospitalPhone,
    string DepartmentName,
    string? RoomNumber,
    string DoctorName,
    string Specialty,
    Guid PatientId,
    string? PatientName,
    DateTimeOffset VisitDateUtc,
    DateTimeOffset? CompletedAtUtc,
    string? ChiefComplaint,
    string Diagnosis,
    string? ClinicalNotes,
    string? VitalsJson,
    string? PrescriptionNumber,
    string? GeneralInstructions,
    DateTimeOffset? FollowUpDateUtc,
    IReadOnlyList<VisitPrescriptionItemDto> PrescriptionItems);

public sealed record HospitalVisitSummaryResponse(
    Guid VisitId,
    Guid BookingId,
    string BookingNumber,
    DateTimeOffset VisitDateUtc,
    DateTimeOffset? CompletedAtUtc,
    Guid HospitalCenterId,
    string HospitalName,
    string DepartmentName,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    string Diagnosis,
    string? ClinicalNotes,
    VisitPrescriptionDto? Prescription);

public sealed record VisitReportItemResponse(
    Guid BookingId,
    string BookingNumber,
    Guid HospitalCenterId,
    string HospitalName,
    Guid DepartmentId,
    string DepartmentName,
    Guid PatientId,
    string? PatientName,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    string BookingType,
    string Priority,
    string Status,
    string PaymentMethod,
    string PaymentStatus,
    decimal PaidAmount,
    DateTimeOffset ScheduledStartUtc,
    DateTimeOffset BookedAtUtc,
    Guid? VisitId,
    string? Diagnosis,
    DateTimeOffset? CompletedAtUtc);

public sealed record SpecialtyAnalyticsItem(
    string Specialty,
    int BookingsCount,
    int CompletedVisitsCount,
    int OnlineCount,
    int WalkInCount);

public sealed record DiagnosisAnalyticsItem(
    string Diagnosis,
    int Count,
    decimal Percentage);

public sealed record StatusAnalyticsItem(
    string Status,
    int Count);

public sealed record DailyTrendAnalyticsItem(
    DateOnly Date,
    int BookingsCount,
    int CompletedVisitsCount,
    int OnlineCount,
    int WalkInCount);

public sealed record ResearchAnalyticsResponse(
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    int TotalBookings,
    int OnlineBookingsCount,
    int WalkInBookingsCount,
    int CompletedVisitsCount,
    int CancelledCount,
    int NoShowCount,
    decimal TotalPaidRevenue,
    IReadOnlyList<SpecialtyAnalyticsItem> BySpecialty,
    IReadOnlyList<DiagnosisAnalyticsItem> ByDiagnosis,
    IReadOnlyList<StatusAnalyticsItem> ByStatus,
    IReadOnlyList<DailyTrendAnalyticsItem> DailyTrends);
