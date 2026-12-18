using Erp.SharedKernel.Entities;

namespace Erp.Modules.Consultations.Entities;

public class Prescription : BaseEntity
{
    private readonly List<PrescriptionItem> _items = [];

    public Guid ConsultationId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid ConsultantProfileId { get; private set; }
    public string PrescriptionNumber { get; private set; } = string.Empty;
    public string? ClinicalDiagnosisSummary { get; private set; }
    public string? InteractionWarnings { get; private set; }
    public string? DietaryAndLifestyleInstructions { get; private set; }
    public int DurationDays { get; private set; }
    public string? PdfDocumentUrl { get; private set; }
    public DateTimeOffset IssuedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public IReadOnlyCollection<PrescriptionItem> Items => _items.AsReadOnly();

    private Prescription() { }

    public static Prescription Create(
        Guid consultationId,
        Guid patientId,
        Guid consultantProfileId,
        string prescriptionNumber,
        string? clinicalDiagnosisSummary,
        string? interactionWarnings,
        string? dietaryAndLifestyleInstructions,
        int durationDays,
        string? pdfDocumentUrl)
    {
        return new Prescription
        {
            ConsultationId = consultationId,
            PatientId = patientId,
            ConsultantProfileId = consultantProfileId,
            PrescriptionNumber = prescriptionNumber,
            ClinicalDiagnosisSummary = clinicalDiagnosisSummary,
            InteractionWarnings = interactionWarnings,
            DietaryAndLifestyleInstructions = dietaryAndLifestyleInstructions,
            DurationDays = durationDays,
            PdfDocumentUrl = pdfDocumentUrl
        };
    }

    public void AddItem(PrescriptionItem item) => _items.Add(item);

    public void AttachPdf(string pdfUrl) => PdfDocumentUrl = pdfUrl;
}
