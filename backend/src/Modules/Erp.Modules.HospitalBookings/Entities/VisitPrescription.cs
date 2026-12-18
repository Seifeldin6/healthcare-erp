using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class VisitPrescription : BaseEntity
{
    private readonly List<VisitPrescriptionItem> _items = [];

    public Guid ClinicalVisitId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid DoctorUserId { get; private set; }
    public string PrescriptionNumber { get; private set; } = string.Empty;
    public string DiagnosisSummary { get; private set; } = string.Empty;
    public string? GeneralInstructions { get; private set; }
    public DateTimeOffset? FollowUpDateUtc { get; private set; }
    public DateTimeOffset IssuedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public IReadOnlyCollection<VisitPrescriptionItem> Items => _items.AsReadOnly();

    private VisitPrescription() { }

    public static VisitPrescription Create(
        Guid clinicalVisitId,
        Guid patientId,
        Guid doctorUserId,
        string prescriptionNumber,
        string diagnosisSummary,
        string? generalInstructions,
        DateTimeOffset? followUpDateUtc)
    {
        return new VisitPrescription
        {
            ClinicalVisitId = clinicalVisitId,
            PatientId = patientId,
            DoctorUserId = doctorUserId,
            PrescriptionNumber = prescriptionNumber,
            DiagnosisSummary = diagnosisSummary,
            GeneralInstructions = generalInstructions,
            FollowUpDateUtc = followUpDateUtc?.ToUniversalTime(),
            IssuedAtUtc = DateTimeOffset.UtcNow
        };
    }

    public void AddItem(VisitPrescriptionItem item) => _items.Add(item);

    // Items are synced inside their prescription, so any item change moves the prescription forward in the change feed.
    public void MarkItemsChanged() => UpdatedAt = DateTimeOffset.UtcNow;
}
