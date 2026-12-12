using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Inpatient.Entities;

public enum ClinicalNoteKind
{
    Nursing,
    DoctorProgress
}

public enum HandoverStatus
{
    Draft,
    Given,
    Acknowledged
}

// Nursing note (nurse) or progress note (doctor of the care team); append-only like every clinical record.
public class ClinicalNote : ClinicalRecord
{
    public ClinicalNoteKind Kind { get; private set; }
    public string Text { get; private set; } = string.Empty;

    private ClinicalNote() { }

    public static ClinicalNote Write(
        Guid? id, Admission admission, ClinicalNoteKind kind, string text, Guid byUserId, string byRole, Guid? deviceId, DateTimeOffset? onDeviceAt,
        Guid? correctsRecordId, ClinicalCorrectionKind? correctionKind, string? reason, DateTimeOffset now)
    {
        var note = new ClinicalNote { Kind = kind, Text = text.Trim() };
        note.Stamp(id, admission, byUserId, byRole, deviceId, onDeviceAt, now);
        note.MarkCorrection(correctsRecordId, correctionKind, reason);
        return note;
    }
}

// Structured SBAR handover of one ward at a shift change. The outgoing nurse edits the draft, gives it, and only the
// receiving nurse acknowledges it; acknowledgment freezes it. Saved with the xmin token.
public class HandoverSession : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid WardId { get; private set; }
    public DateOnly ShiftDate { get; private set; }
    public string ShiftCode { get; private set; } = string.Empty;
    public Guid OutgoingNurseUserId { get; private set; }
    public Guid ReceivingNurseUserId { get; private set; }
    public HandoverStatus Status { get; private set; } = HandoverStatus.Draft;
    public DateTimeOffset? GivenAtUtc { get; private set; }
    public DateTimeOffset? AcknowledgedAtUtc { get; private set; }
    public string? AcknowledgmentNote { get; private set; }
    public uint RowVersion { get; private set; }

    public List<HandoverEntry> Entries { get; private set; } = [];

    private HandoverSession() { }

    public static HandoverSession Start(Guid? id, Guid tenantId, Guid branchId, Guid wardId, DateOnly shiftDate, string shiftCode, Guid outgoingNurseUserId, Guid receivingNurseUserId, DateTimeOffset now)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            BranchId = branchId,
            WardId = wardId,
            ShiftDate = shiftDate,
            ShiftCode = shiftCode.Trim(),
            OutgoingNurseUserId = outgoingNurseUserId,
            ReceivingNurseUserId = receivingNurseUserId,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = outgoingNurseUserId.ToString(),
            UpdatedBy = outgoingNurseUserId.ToString()
        };

    // Returns the entries that replace the draft's previous ones; the caller removes the old rows.
    public IReadOnlyList<HandoverEntry> ReplaceEntries(IEnumerable<(Guid AdmissionId, Guid PatientId, string? Situation, string? Background, string? Assessment, string? Recommendation)> entries, Guid byUserId, DateTimeOffset now)
    {
        EnsureDraft(byUserId);
        Entries = entries.Select(e => HandoverEntry.Create(Id, e.AdmissionId, e.PatientId, e.Situation, e.Background, e.Assessment, e.Recommendation, now)).ToList();
        Touch(byUserId, now);
        return Entries;
    }

    public void Give(Guid byUserId, DateTimeOffset now)
    {
        EnsureDraft(byUserId);
        if (Entries.Count == 0)
            throw new DomainException("VALIDATION_ERROR", "A handover needs at least one patient entry.", 400);
        Status = HandoverStatus.Given;
        GivenAtUtc = now;
        Touch(byUserId, now);
    }

    public void Acknowledge(Guid byUserId, string? note, DateTimeOffset now)
    {
        if (byUserId != ReceivingNurseUserId)
            throw new DomainException("FORBIDDEN", "Only the receiving nurse acknowledges this handover.", 403);
        if (Status == HandoverStatus.Acknowledged)
            throw new DomainException("HANDOVER_ALREADY_ACKNOWLEDGED", "The handover was already acknowledged.", 409);
        if (Status != HandoverStatus.Given)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The handover has not been given yet.", 409);
        Status = HandoverStatus.Acknowledged;
        AcknowledgedAtUtc = now;
        AcknowledgmentNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Touch(byUserId, now);
    }

    private void EnsureDraft(Guid byUserId)
    {
        if (byUserId != OutgoingNurseUserId)
            throw new DomainException("FORBIDDEN", "Only the outgoing nurse edits and gives this handover.", 403);
        if (Status != HandoverStatus.Draft)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The handover was already given; it can no longer change.", 409);
    }

    private void Touch(Guid byUserId, DateTimeOffset now)
    {
        UpdatedAt = now;
        UpdatedBy = byUserId.ToString();
    }
}

public class HandoverEntry
{
    public Guid Id { get; private set; }
    public Guid HandoverSessionId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid PatientId { get; private set; }
    public string? Situation { get; private set; }
    public string? Background { get; private set; }
    public string? Assessment { get; private set; }
    public string? Recommendation { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private HandoverEntry() { }

    public static HandoverEntry Create(Guid sessionId, Guid admissionId, Guid patientId, string? situation, string? background, string? assessment, string? recommendation, DateTimeOffset now)
        => new()
        {
            Id = Guid.NewGuid(),
            HandoverSessionId = sessionId,
            AdmissionId = admissionId,
            PatientId = patientId,
            Situation = Clean(situation),
            Background = Clean(background),
            Assessment = Clean(assessment),
            Recommendation = Clean(recommendation),
            CreatedAt = now
        };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
