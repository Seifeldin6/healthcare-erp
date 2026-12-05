using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class ClinicalVisit : BaseEntity
{
    public Guid BookingId { get; private set; }
    public Guid HospitalCenterId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid DoctorUserId { get; private set; }
    public string DoctorName { get; private set; } = string.Empty;
    public string Specialty { get; private set; } = string.Empty;
    public string? ChiefComplaint { get; private set; }
    public string Diagnosis { get; private set; } = string.Empty;
    public string? ClinicalNotes { get; private set; }
    public string? VitalsJson { get; private set; }
    public DateTimeOffset VisitedAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public bool IsCompleted { get; private set; }

    private ClinicalVisit() { }

    public static ClinicalVisit Create(
        Guid bookingId,
        Guid hospitalCenterId,
        Guid departmentId,
        Guid patientId,
        Guid doctorUserId,
        string doctorName,
        string specialty,
        string? chiefComplaint,
        string diagnosis,
        string? clinicalNotes,
        string? vitalsJson,
        bool markCompleted = true)
    {
        var now = DateTimeOffset.UtcNow;
        return new ClinicalVisit
        {
            BookingId = bookingId,
            HospitalCenterId = hospitalCenterId,
            DepartmentId = departmentId,
            PatientId = patientId,
            DoctorUserId = doctorUserId,
            DoctorName = doctorName,
            Specialty = specialty,
            ChiefComplaint = chiefComplaint,
            Diagnosis = diagnosis,
            ClinicalNotes = clinicalNotes,
            VitalsJson = vitalsJson,
            VisitedAtUtc = now,
            CompletedAtUtc = markCompleted ? now : null,
            IsCompleted = markCompleted
        };
    }

    public void UpdateClinicalDetails(string diagnosis, string? clinicalNotes, string? vitalsJson, bool complete)
    {
        Diagnosis = diagnosis;
        ClinicalNotes = clinicalNotes;
        VitalsJson = vitalsJson;
        if (complete && !IsCompleted)
        {
            IsCompleted = true;
            CompletedAtUtc = DateTimeOffset.UtcNow;
        }
    }
}
