using Erp.Modules.Inpatient.Entities;

namespace Erp.Modules.Inpatient.Endpoints;

public sealed record CreateRoomTypeRequest(string Code, string Name, decimal? ElectiveDepositAmount = null, Guid? Id = null);

public sealed record UpdateRoomTypeRequest(string Name, decimal? ElectiveDepositAmount, bool IsActive);

public sealed record RoomTypeResponse(Guid Id, string Code, string Name, decimal? ElectiveDepositAmount, bool IsActive);

public sealed record CreateWardRequest(Guid BranchId, string Code, string Name, WardType WardType, GenderPolicy GenderPolicy, Guid? Id = null);

public sealed record UpdateWardRequest(string Name, WardType WardType, GenderPolicy GenderPolicy, bool IsActive);

public sealed record WardResponse(Guid Id, Guid BranchId, string Code, string Name, string WardType, string GenderPolicy, bool IsActive);

public sealed record CreateRoomRequest(string Code, Guid RoomTypeId, Guid? Id = null);

public sealed record RoomResponse(Guid Id, Guid WardId, Guid RoomTypeId, string Code, bool IsActive);

public sealed record CreateBedRequest(string Label, Guid? Id = null);

public sealed record UpdateBedRequest(string Label, bool IsActive);

public sealed record BedStatusChangeRequest(string? Reason = null);

public sealed record BedResponse(
    Guid Id,
    Guid RoomId,
    string Label,
    string Status,
    DateTimeOffset StatusChangedAtUtc,
    Guid? ReservedForRequestId,
    Guid? CurrentAdmissionId,
    bool IsActive);

// CensusLocalTime as "HH:mm" in Inpatient:TimeZone.
public sealed record UpdateInpatientSettingsRequest(string CensusLocalTime, int MinimumChargedDays, bool RequireElectiveDeposit);

public sealed record InpatientSettingsResponse(string CensusLocalTime, int MinimumChargedDays, bool RequireElectiveDeposit, string TimeZone);

public sealed record CreateAdmissionRequestRequest(
    Guid PatientId,
    Guid BranchId,
    Guid AttendingDoctorUserId,
    AdmissionType AdmissionType,
    Guid? SourceBookingId = null,
    WardType? RequestedWardType = null,
    Guid? RequestedRoomTypeId = null,
    DateOnly? ExpectedAdmissionDate = null,
    int? ExpectedLengthOfStayDays = null,
    Guid? PayerId = null,
    string? ClinicalReason = null,
    string? ProvisionalDiagnosisCode = null,
    Guid? Id = null);

public sealed record ReasonRequest(string Reason);

// ClinicalReason and ProvisionalDiagnosisCode are filled only for a Doctor or Nurse reading one request.
public sealed record AdmissionRequestResponse(
    Guid Id,
    Guid BranchId,
    Guid PatientId,
    string? PatientName,
    string SourceType,
    Guid? SourceBookingId,
    Guid RequestedByUserId,
    string RequestedByRole,
    Guid AttendingDoctorUserId,
    string? AttendingDoctorName,
    string AdmissionType,
    string? RequestedWardType,
    Guid? RequestedRoomTypeId,
    DateOnly? ExpectedAdmissionDate,
    int? ExpectedLengthOfStayDays,
    Guid? PayerId,
    string Status,
    DateTimeOffset ExpiresAtUtc,
    Guid? AdmissionId,
    string? CancelReason,
    DateTimeOffset CreatedAtUtc,
    string? ClinicalReason,
    string? ProvisionalDiagnosisCode);

public sealed record InitialDepositRequest(decimal Amount, DepositMethod Method, string? ProvisionalReceiptReference = null);

public sealed record AdmitPatientRequest(
    Guid BedId,
    Guid? AdmissionRequestId = null,
    Guid? PatientId = null,
    Guid? AttendingDoctorUserId = null,
    AdmissionType? AdmissionType = null,
    DateOnly? ExpectedDischargeDate = null,
    Guid? PayerId = null,
    bool OverrideGenderPolicy = false,
    string? OverrideReason = null,
    InitialDepositRequest? InitialDeposit = null,
    Guid? Id = null);

public sealed record TransferPatientRequest(Guid ToBedId, string Reason, bool OverrideGenderPolicy = false, Guid? Id = null);

public sealed record DischargeSummaryRequest(
    string PrimaryDiagnosisCode,
    string Summary,
    List<string>? SecondaryDiagnosisCodes = null,
    List<DischargeMedication>? DischargeMedications = null,
    string? FollowUpInstructions = null);

public sealed record OrderDischargeRequest(DischargeType DischargeType, DischargeSummaryRequest Summary, DateOnly? ExpectedDischargeDate = null);

public sealed record DischargePatientRequest(DateTimeOffset? DischargedAtUtc = null, DischargeType? DischargeType = null);

public sealed record AddCareTeamMemberRequest(Guid UserId, CareTeamRole Role, Guid? Id = null);

public sealed record ChangeAttendingDoctorRequest(Guid DoctorUserId, string? Reason = null);

public sealed record CareTeamMemberResponse(Guid Id, Guid UserId, string? Name, string Role, DateTimeOffset AddedAtUtc);

public sealed record AdmissionResponse(
    Guid Id,
    string AdmissionNumber,
    Guid BranchId,
    Guid PatientId,
    string? PatientName,
    long? FileNumber,
    Guid? AdmissionRequestId,
    Guid? SourceBookingId,
    Guid WardId,
    string? WardName,
    Guid BedId,
    string? BedLabel,
    string? RoomTypeCode,
    Guid AttendingDoctorUserId,
    string? AttendingDoctorName,
    Guid? PayerId,
    string AdmissionType,
    string Status,
    DateTimeOffset AdmittedAtUtc,
    DateOnly? ExpectedDischargeDate,
    string? DischargeType,
    DateTimeOffset? DischargeOrderedAtUtc,
    DateTimeOffset? DischargedAtUtc,
    bool SummaryPending,
    string? CancelReason,
    IReadOnlyList<CareTeamMemberResponse> CareTeam,
    DepositResponse? InitialDeposit = null);

public sealed record DischargeSummaryResponse(
    Guid Id,
    Guid AdmissionId,
    int Version,
    string PrimaryDiagnosisCode,
    IReadOnlyList<string> SecondaryDiagnosisCodes,
    string Summary,
    IReadOnlyList<DischargeMedication> DischargeMedications,
    string? FollowUpInstructions,
    Guid AuthorDoctorUserId,
    DateTimeOffset CreatedAtUtc);

public sealed record AdmissionHistoryResponse(
    Guid Id,
    string Action,
    Guid ActorUserId,
    string ActorRole,
    Guid? FromBedId,
    Guid? ToBedId,
    string? Reason,
    DateTimeOffset OccurredAtUtc);

public sealed record RecordDepositRequest(decimal Amount, DepositMethod Method, string? ProvisionalReceiptReference = null, Guid? Id = null);

// ApprovalCode is needed only from Reception when the tenant's refund mode is ReceptionWithApprovalCode.
public sealed record RefundDepositRequest(decimal Amount, DepositMethod Method, string Reason, Guid? Id = null, bool OverrideUnpaidCharges = false, string? ApprovalCode = null);

public sealed record IssueDepositRefundApprovalCodeRequest(decimal Amount);

// The plain code is returned once, to the issuer only; it is never stored or logged.
public sealed record DepositRefundApprovalCodeResponse(Guid CodeId, Guid AdmissionId, decimal Amount, string Code, DateTimeOffset ExpiresAtUtc);

public sealed record DepositResponse(
    Guid Id,
    Guid AdmissionId,
    decimal Amount,
    string Currency,
    string Method,
    string ReceiptNumber,
    string? ProvisionalReceiptReference,
    Guid ReceivedByUserId,
    DateTimeOffset ReceivedAtUtc);

public sealed record DepositRefundResponse(
    Guid Id,
    Guid AdmissionId,
    decimal Amount,
    string Currency,
    string Method,
    string Reason,
    Guid RefundedByUserId,
    DateTimeOffset RefundedAtUtc);

public sealed record AdmissionDepositsResponse(
    Guid AdmissionId,
    IReadOnlyList<DepositResponse> Deposits,
    IReadOnlyList<DepositRefundResponse> Refunds,
    decimal TotalDeposited,
    decimal TotalRefunded,
    decimal Balance);

// The bed board never carries clinical fields, so the desk may read it.
public sealed record BedBoardBed(
    Guid BedId,
    string Label,
    Guid RoomId,
    string RoomCode,
    string RoomTypeCode,
    string Status,
    DateTimeOffset StatusSinceUtc,
    Guid? AdmissionId,
    string? AdmissionNumber,
    string? PatientName,
    long? FileNumber,
    DateTimeOffset? AdmittedAtUtc,
    DateOnly? ExpectedDischargeDate,
    bool DischargeOrdered,
    string? AttendingDoctorName);

public sealed record BedBoardWard(
    Guid WardId,
    string Code,
    string Name,
    string WardType,
    string GenderPolicy,
    IReadOnlyDictionary<string, int> BedsByStatus,
    decimal OccupancyRate,
    int ExpectedDischargesToday,
    IReadOnlyList<BedBoardBed> Beds);

public sealed record BedBoardResponse(Guid BranchId, DateOnly Today, int PendingAdmissionRequests, IReadOnlyList<BedBoardWard> Wards);

// What the patient app shows. A guardian's view (StatusOnly) carries only status, branch, ward and times.
public sealed record PatientAdmissionResponse(
    Guid AdmissionId,
    string Status,
    Guid BranchId,
    string? BranchName,
    string? WardName,
    DateTimeOffset AdmittedAtUtc,
    DateTimeOffset? DischargedAtUtc,
    bool StatusOnly,
    string? AdmissionNumber,
    PatientDischargeSummary? DischargeSummary);

public sealed record PatientDischargeSummary(
    string Summary,
    IReadOnlyList<DischargeMedication> DischargeMedications,
    string? FollowUpInstructions,
    DateTimeOffset WrittenAtUtc);

public sealed record BedSyncDto(Guid RoomId, Guid WardId, string Label, string Status, DateTimeOffset StatusChangedAtUtc, Guid? CurrentAdmissionId, bool IsActive);

public sealed record AdmissionSyncDto(
    string AdmissionNumber,
    Guid BranchId,
    Guid PatientId,
    Guid CurrentWardId,
    Guid CurrentBedId,
    Guid AttendingDoctorUserId,
    string AdmissionType,
    string Status,
    DateTimeOffset AdmittedAtUtc,
    DateOnly? ExpectedDischargeDate,
    DateTimeOffset? DischargedAtUtc);
