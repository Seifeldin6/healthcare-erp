using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Inpatient.Entities;

// The admission aggregate: Admitted -> DischargeOrdered -> Discharged, with Admitted -> Discharged for a patient who
// leaves against medical advice or dies, and Admitted -> Cancelled for an admission made in error. It owns its bed stays,
// care team and history; the records each change creates are collected in NewRecords and stored by the caller in the
// same transaction (with the bed change and the outbox events). Saved with the xmin token.
public class Admission : BaseEntity
{
    private readonly List<object> _newRecords = [];

    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid? AdmissionRequestId { get; private set; }
    public Guid? SourceBookingId { get; private set; }
    public long AdmissionSequence { get; private set; }
    public string AdmissionNumber { get; private set; } = string.Empty;
    public Guid AttendingDoctorUserId { get; private set; }
    public Guid CurrentBedId { get; private set; }
    public Guid CurrentWardId { get; private set; }
    public Guid? PayerId { get; private set; }
    public AdmissionType AdmissionType { get; private set; }
    public AdmissionStatus Status { get; private set; } = AdmissionStatus.Admitted;
    public DateTimeOffset AdmittedAtUtc { get; private set; }
    public Guid AdmittedByUserId { get; private set; }
    public DateOnly? ExpectedDischargeDate { get; private set; }
    public DischargeType? DischargeType { get; private set; }
    public DateTimeOffset? DischargeOrderedAtUtc { get; private set; }
    public Guid? DischargeOrderedByUserId { get; private set; }
    public DateTimeOffset? DischargedAtUtc { get; private set; }
    public Guid? DischargedByUserId { get; private set; }
    public bool SummaryPending { get; private set; }
    public string? CancelReason { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public string? EarlyWarningExclusionReason { get; private set; }
    public uint RowVersion { get; private set; }

    public List<BedStay> Stays { get; private set; } = [];
    public List<AdmissionCareTeamMember> CareTeam { get; private set; } = [];

    private Admission() { }

    public IReadOnlyList<object> NewRecords => _newRecords;

    public bool IsOpen => Status is AdmissionStatus.Admitted or AdmissionStatus.DischargeOrdered;

    public BedStay? OpenStay => Stays.FirstOrDefault(s => s.EndedAtUtc is null);

    public static Admission Admit(
        Guid? id,
        Guid tenantId,
        Guid branchId,
        Guid patientId,
        Guid? admissionRequestId,
        Guid? sourceBookingId,
        long sequence,
        Guid attendingDoctorUserId,
        Guid bedId,
        Guid wardId,
        string roomTypeCode,
        Guid? payerId,
        AdmissionType admissionType,
        DateOnly? expectedDischargeDate,
        Guid byUserId,
        string byRole,
        DateTimeOffset now)
    {
        var admission = new Admission
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            BranchId = branchId,
            PatientId = patientId,
            AdmissionRequestId = admissionRequestId,
            SourceBookingId = sourceBookingId,
            AdmissionSequence = sequence,
            AdmissionNumber = $"A-{sequence:D8}",
            AttendingDoctorUserId = attendingDoctorUserId,
            CurrentBedId = bedId,
            CurrentWardId = wardId,
            PayerId = payerId,
            AdmissionType = admissionType,
            AdmittedAtUtc = now,
            AdmittedByUserId = byUserId,
            ExpectedDischargeDate = expectedDischargeDate,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = byUserId.ToString(),
            UpdatedBy = byUserId.ToString()
        };

        admission.OpenStayIn(Guid.NewGuid(), bedId, wardId, roomTypeCode, byUserId, now);
        admission.AddMember(Guid.NewGuid(), attendingDoctorUserId, CareTeamRole.Attending, byUserId, now);
        admission.Record(AdmissionHistoryAction.Admitted, byUserId, byRole, null, bedId, null, now);
        return admission;
    }

    // Returns the bed the patient leaves; it goes to cleaning.
    public Guid Transfer(Guid? newStayId, Guid toBedId, Guid toWardId, string roomTypeCode, string reason, Guid byUserId, string byRole, DateTimeOffset now)
    {
        EnsureOpen();
        if (toBedId == CurrentBedId)
            throw new DomainException("BED_NOT_AVAILABLE", "The patient already lies in this bed.");

        var fromBedId = CurrentBedId;
        OpenStay!.End(BedStayEndReason.Transfer, reason, now);
        OpenStayIn(newStayId ?? Guid.NewGuid(), toBedId, toWardId, roomTypeCode, byUserId, now);
        CurrentBedId = toBedId;
        CurrentWardId = toWardId;
        Record(AdmissionHistoryAction.Transferred, byUserId, byRole, fromBedId, toBedId, reason, now);
        return fromBedId;
    }

    public void ChangeAttending(Guid doctorUserId, Guid byUserId, string byRole, DateTimeOffset now)
    {
        EnsureOpen();
        if (doctorUserId == AttendingDoctorUserId)
            return;

        foreach (var member in CareTeam.Where(m => m.IsActive && m.Role == CareTeamRole.Attending))
            member.Remove(byUserId, now);
        // A consulting doctor who becomes attending keeps the open row (one open row per user and admission).
        if (CareTeam.FirstOrDefault(m => m.IsActive && m.UserId == doctorUserId) is { } existing)
            existing.MakeAttending();
        else
            AddMember(Guid.NewGuid(), doctorUserId, CareTeamRole.Attending, byUserId, now);
        Touch(byUserId, now);
        AttendingDoctorUserId = doctorUserId;
        Record(AdmissionHistoryAction.AttendingChanged, byUserId, byRole, null, null, null, now);
    }

    // Adding a member who is already on the team returns the open row (idempotent for offline retries).
    public AdmissionCareTeamMember AddCareTeamMember(Guid? id, Guid userId, CareTeamRole role, Guid byUserId, string byRole, DateTimeOffset now)
    {
        EnsureOpen();
        if (role == CareTeamRole.Attending)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The attending doctor is changed through the attending doctor route.");

        var existing = CareTeam.FirstOrDefault(m => m.IsActive && m.UserId == userId);
        if (existing is not null)
            return existing;

        var member = AddMember(id ?? Guid.NewGuid(), userId, role, byUserId, now);
        Record(AdmissionHistoryAction.CareTeamChanged, byUserId, byRole, null, null, $"{role} added", now);
        return member;
    }

    public AdmissionCareTeamMember RemoveCareTeamMember(Guid memberId, Guid byUserId, string byRole, DateTimeOffset now)
    {
        EnsureOpen();
        var member = CareTeam.FirstOrDefault(m => m.Id == memberId && m.IsActive)
                     ?? throw new DomainException("CARE_TEAM_MEMBER_NOT_FOUND", "The care team member could not be found.", 404);
        if (member.Role == CareTeamRole.Attending)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The attending doctor cannot be removed; name another attending doctor instead.");

        member.Remove(byUserId, now);
        Touch(byUserId, now);
        Record(AdmissionHistoryAction.CareTeamChanged, byUserId, byRole, null, null, $"{member.Role} removed", now);
        return member;
    }

    public bool IsClinicianOnTeam(Guid userId)
        => CareTeam.Any(m => m.IsActive && m.UserId == userId && m.Role is CareTeamRole.Attending or CareTeamRole.Consulting);

    public bool IsPrimaryNurse(Guid userId)
        => CareTeam.Any(m => m.IsActive && m.UserId == userId && m.Role == CareTeamRole.PrimaryNurse);

    // The attending doctor excludes an admission from early warning scoring (pregnancy, end-of-life care); null includes it again.
    public void SetEarlyWarningExclusion(string? reason, Guid byUserId, DateTimeOffset now)
    {
        EnsureOpen();
        EarlyWarningExclusionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Touch(byUserId, now);
    }

    public void OrderDischarge(DischargeType type, DateOnly? expectedDischargeDate, Guid byUserId, string byRole, DateTimeOffset now)
    {
        if (Status != AdmissionStatus.Admitted)
            throw new DomainException("INVALID_STATUS_TRANSITION", "A discharge can be ordered only for an admitted patient without an open order.");
        Status = AdmissionStatus.DischargeOrdered;
        DischargeType = type;
        DischargeOrderedAtUtc = now;
        DischargeOrderedByUserId = byUserId;
        if (expectedDischargeDate.HasValue)
            ExpectedDischargeDate = expectedDischargeDate;
        Touch(byUserId, now);
        Record(AdmissionHistoryAction.DischargeOrdered, byUserId, byRole, null, null, type.ToString(), now);
    }

    public void WithdrawDischargeOrder(Guid byUserId, string byRole, string? reason, DateTimeOffset now)
    {
        if (Status != AdmissionStatus.DischargeOrdered)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The admission has no open discharge order.");
        Status = AdmissionStatus.Admitted;
        DischargeType = null;
        DischargeOrderedAtUtc = null;
        DischargeOrderedByUserId = null;
        Touch(byUserId, now);
        Record(AdmissionHistoryAction.DischargeWithdrawn, byUserId, byRole, null, null, reason, now);
    }

    public DischargeSummary WriteSummary(int version, DischargeSummaryContent content, Guid doctorUserId, DateTimeOffset now)
    {
        if (Status is AdmissionStatus.Admitted or AdmissionStatus.Cancelled)
            throw new DomainException("INVALID_STATUS_TRANSITION", "A discharge summary is written with the discharge order or after the discharge.");
        var summary = DischargeSummary.Create(Id, version, content, doctorUserId, now);
        _newRecords.Add(summary);
        SummaryPending = false;
        Touch(doctorUserId, now);
        if (version > 1)
            Record(AdmissionHistoryAction.DischargeSummaryUpdated, doctorUserId, Roles.Doctor, null, null, $"Version {version}", now);
        return summary;
    }

    // With an order anyone of the admitting roles records the departure (a death only a doctor). Without an order only a
    // departure against medical advice (doctor or nurse) or a death (doctor) is possible, and the summary is then pending.
    // Returns the bed the patient leaves; it goes to cleaning.
    public Guid Discharge(DischargeType? requestedType, DateTimeOffset dischargedAtUtc, Guid byUserId, string byRole, DateTimeOffset now)
    {
        var isDoctor = byRole == Roles.Doctor;
        DischargeType type;
        if (Status == AdmissionStatus.DischargeOrdered)
        {
            type = DischargeType!.Value;
            if (requestedType is { } requested && requested != type && requested is not (Entities.DischargeType.AgainstMedicalAdvice or Entities.DischargeType.Death))
                throw new DomainException("INVALID_STATUS_TRANSITION", "The discharge type differs from the doctor's order; withdraw and order again.");
            if (requestedType is Entities.DischargeType.AgainstMedicalAdvice or Entities.DischargeType.Death)
                type = requestedType.Value;
            // Reclassifying an ordered discharge as against medical advice is a clinical record: never a desk role.
            if (type == Entities.DischargeType.AgainstMedicalAdvice && type != DischargeType!.Value && !isDoctor && byRole != Roles.Nurse)
                throw new DomainException("FORBIDDEN", "A departure against medical advice is recorded by a doctor or a nurse.", 403);
        }
        else if (Status == AdmissionStatus.Admitted)
        {
            if (requestedType is not (Entities.DischargeType.AgainstMedicalAdvice or Entities.DischargeType.Death))
                throw new DomainException("INVALID_STATUS_TRANSITION", "A routine discharge needs a doctor's discharge order first.");
            type = requestedType.Value;
            if (type == Entities.DischargeType.AgainstMedicalAdvice && !isDoctor && byRole != Roles.Nurse)
                throw new DomainException("FORBIDDEN", "A departure against medical advice without an order is recorded by a doctor or a nurse.", 403);
            SummaryPending = true;
        }
        else
        {
            throw new DomainException("INVALID_STATUS_TRANSITION", "The admission is already closed.");
        }

        if (type == Entities.DischargeType.Death && !isDoctor)
            throw new DomainException("FORBIDDEN", "A death is recorded by a doctor.", 403);
        if (dischargedAtUtc < AdmittedAtUtc || dischargedAtUtc > now.AddMinutes(5))
            throw new DomainException("INVALID_STATUS_TRANSITION", "The discharge time must lie between the admission and now.");

        var bedId = CurrentBedId;
        OpenStay!.End(BedStayEndReason.Discharge, null, dischargedAtUtc);
        Status = AdmissionStatus.Discharged;
        DischargeType = type;
        DischargedAtUtc = dischargedAtUtc;
        DischargedByUserId = byUserId;
        Touch(byUserId, now);
        Record(AdmissionHistoryAction.Discharged, byUserId, byRole, bedId, null, type.ToString(), now);
        return bedId;
    }

    // Admitted in error: only while nothing clinical was recorded and inside the cancel window. Returns the bed, which is
    // free at once.
    public Guid CancelAsError(string reason, TimeSpan window, bool hasClinicalRecord, Guid byUserId, string byRole, DateTimeOffset now)
    {
        if (Status != AdmissionStatus.Admitted || now - AdmittedAtUtc > window || hasClinicalRecord)
            throw new DomainException("ADMISSION_CANCEL_NOT_ALLOWED", "This admission can no longer be cancelled as made in error.");

        var bedId = CurrentBedId;
        OpenStay!.End(BedStayEndReason.Cancelled, reason, now);
        Status = AdmissionStatus.Cancelled;
        CancelReason = reason.Trim();
        CancelledAtUtc = now;
        Touch(byUserId, now);
        Record(AdmissionHistoryAction.Cancelled, byUserId, byRole, bedId, null, reason, now);
        return bedId;
    }

    // The bed stay that covered an instant, for the census.
    public BedStay? StayAt(DateTimeOffset instant)
        => Stays.FirstOrDefault(s => s.StartedAtUtc <= instant && (s.EndedAtUtc is null || s.EndedAtUtc > instant));

    public void ClearNewRecords() => _newRecords.Clear();

    private void EnsureOpen()
    {
        if (!IsOpen)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The admission is closed.");
    }

    private void OpenStayIn(Guid stayId, Guid bedId, Guid wardId, string roomTypeCode, Guid byUserId, DateTimeOffset now)
    {
        var stay = BedStay.Start(stayId, Id, bedId, wardId, roomTypeCode, now);
        Stays.Add(stay);
        _newRecords.Add(stay);
        Touch(byUserId, now);
    }

    private AdmissionCareTeamMember AddMember(Guid id, Guid userId, CareTeamRole role, Guid byUserId, DateTimeOffset now)
    {
        var member = AdmissionCareTeamMember.Create(id, Id, userId, role, byUserId, now);
        CareTeam.Add(member);
        _newRecords.Add(member);
        Touch(byUserId, now);
        return member;
    }

    private void Record(AdmissionHistoryAction action, Guid actorUserId, string actorRole, Guid? fromBedId, Guid? toBedId, string? reason, DateTimeOffset now)
        => _newRecords.Add(AdmissionHistory.Create(Id, action, actorUserId, actorRole, fromBedId, toBedId, reason, now));

    private void Touch(Guid byUserId, DateTimeOffset now)
    {
        UpdatedBy = byUserId.ToString();
        UpdatedAt = now;
    }
}

public class BedStay
{
    public Guid Id { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid BedId { get; private set; }
    public Guid WardId { get; private set; }
    public string RoomTypeCode { get; private set; } = string.Empty;
    public DateTimeOffset StartedAtUtc { get; private set; }
    public DateTimeOffset? EndedAtUtc { get; private set; }
    public BedStayEndReason? EndReason { get; private set; }
    public string? TransferReason { get; private set; }

    private BedStay() { }

    public static BedStay Start(Guid id, Guid admissionId, Guid bedId, Guid wardId, string roomTypeCode, DateTimeOffset now)
        => new() { Id = id, AdmissionId = admissionId, BedId = bedId, WardId = wardId, RoomTypeCode = roomTypeCode, StartedAtUtc = now };

    public void End(BedStayEndReason reason, string? note, DateTimeOffset at)
    {
        EndedAtUtc = at < StartedAtUtc ? StartedAtUtc : at;
        EndReason = reason;
        TransferReason = note;
    }
}

public class AdmissionCareTeamMember
{
    public Guid Id { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid UserId { get; private set; }
    public CareTeamRole Role { get; private set; }
    public DateTimeOffset AddedAtUtc { get; private set; }
    public Guid AddedByUserId { get; private set; }
    public DateTimeOffset? RemovedAtUtc { get; private set; }
    public Guid? RemovedByUserId { get; private set; }

    private AdmissionCareTeamMember() { }

    public bool IsActive => RemovedAtUtc is null;

    public static AdmissionCareTeamMember Create(Guid id, Guid admissionId, Guid userId, CareTeamRole role, Guid byUserId, DateTimeOffset now)
        => new() { Id = id, AdmissionId = admissionId, UserId = userId, Role = role, AddedAtUtc = now, AddedByUserId = byUserId };

    public void Remove(Guid byUserId, DateTimeOffset now)
    {
        RemovedAtUtc ??= now;
        RemovedByUserId ??= byUserId;
    }

    public void MakeAttending() => Role = CareTeamRole.Attending;
}

public class AdmissionHistory
{
    public Guid Id { get; private set; }
    public Guid AdmissionId { get; private set; }
    public AdmissionHistoryAction Action { get; private set; }
    public Guid ActorUserId { get; private set; }
    public string ActorRole { get; private set; } = string.Empty;
    public Guid? FromBedId { get; private set; }
    public Guid? ToBedId { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }

    private AdmissionHistory() { }

    public static AdmissionHistory Create(Guid admissionId, AdmissionHistoryAction action, Guid actorUserId, string actorRole, Guid? fromBedId, Guid? toBedId, string? reason, DateTimeOffset now)
        => new()
        {
            Id = Guid.NewGuid(),
            AdmissionId = admissionId,
            Action = action,
            ActorUserId = actorUserId,
            ActorRole = actorRole,
            FromBedId = fromBedId,
            ToBedId = toBedId,
            Reason = reason,
            OccurredAtUtc = now
        };
}

public sealed record DischargeMedication(string Name, string? Dose, string? Frequency, string? Duration, string? Instructions);

public sealed record DischargeSummaryContent(
    string PrimaryDiagnosisCode,
    IReadOnlyList<string> SecondaryDiagnosisCodes,
    string Summary,
    IReadOnlyList<DischargeMedication> DischargeMedications,
    string? FollowUpInstructions);

// A new version for every change; versions are never edited.
public class DischargeSummary
{
    public Guid Id { get; private set; }
    public Guid AdmissionId { get; private set; }
    public int Version { get; private set; }
    public string PrimaryDiagnosisCode { get; private set; } = string.Empty;
    public string SecondaryDiagnosisCodesJson { get; private set; } = "[]";
    public string Summary { get; private set; } = string.Empty;
    public string DischargeMedicationsJson { get; private set; } = "[]";
    public string? FollowUpInstructions { get; private set; }
    public Guid AuthorDoctorUserId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private DischargeSummary() { }

    public static DischargeSummary Create(Guid admissionId, int version, DischargeSummaryContent content, Guid doctorUserId, DateTimeOffset now)
        => new()
        {
            Id = Guid.NewGuid(),
            AdmissionId = admissionId,
            Version = version,
            PrimaryDiagnosisCode = content.PrimaryDiagnosisCode.Trim().ToUpperInvariant(),
            SecondaryDiagnosisCodesJson = System.Text.Json.JsonSerializer.Serialize(content.SecondaryDiagnosisCodes.Select(c => c.Trim().ToUpperInvariant())),
            Summary = content.Summary.Trim(),
            DischargeMedicationsJson = System.Text.Json.JsonSerializer.Serialize(content.DischargeMedications),
            FollowUpInstructions = string.IsNullOrWhiteSpace(content.FollowUpInstructions) ? null : content.FollowUpInstructions.Trim(),
            AuthorDoctorUserId = doctorUserId,
            CreatedAtUtc = now
        };
}
